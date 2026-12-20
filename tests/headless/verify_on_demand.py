"""Exercise the installed primary, two disposable Git worktrees and one private Rider JVM on Windows."""
import argparse
import concurrent.futures
from contextlib import ExitStack
import hashlib
import http.client
import json
import os
from pathlib import Path
import shutil
import socket
import subprocess
import sys
import tempfile
import threading
import time
import urllib.request

ROOT = Path(__file__).resolve().parents[2]
HTTP = urllib.request.build_opener(urllib.request.ProxyHandler({}))
PROJECT = "ManagedProbe.csproj"
SOURCE = "Caller.cs"
SOLUTION = "ManagedProbe.slnx"


def command(*args, cwd=None):
    result = subprocess.run(list(map(str, args)), cwd=cwd, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    if result.returncode:
        print(f"{args[0]} exited {result.returncode}: {result.stdout[-3000:]}", file=sys.stderr, flush=True)
        raise RuntimeError(f"{args[0]} exited {result.returncode}: {result.stdout[-3000:]}")
    return result.stdout


def wait_until(observation, seconds, description):
    end = time.monotonic() + seconds
    while time.monotonic() < end:
        try:
            if value := observation():
                return value
        except OSError:
            pass
        time.sleep(.25)
    raise AssertionError("Timed out waiting for " + description)


SETTINGS = ('<wpf:ResourceDictionary xml:space="preserve" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" '
            'xmlns:s="clr-namespace:System;assembly=mscorlib" xmlns:wpf="http://schemas.microsoft.com/winfx/2006/xaml/presentation">'
            '{}</wpf:ResourceDictionary>')
SEVERITY = '<s:String x:Key="/Default/CodeInspection/Highlighting/InspectionSeverities/={}/@EntryIndexedValue">{}</s:String>'
INJECTION = "/Default/Environment/InjectedLayers/"


def everyday_settings(appdata, rider):
    """An everyday Rider's global settings in an APPDATA of their own, as Rider writes them: they raise InconsistentNaming
    to an error, and inject a personal file, by a path relative to the global file itself, which hides InconsistentNaming
    and UnusedField.Compiler. The global file applies over the file it injects."""
    product = json.loads((rider / "product-info.json").read_text(encoding="utf-8-sig"))["dataDirectoryName"]
    host = appdata / "JetBrains" / product / "resharper-host"
    personal = appdata / "JetBrains/Shared/vAny/Personal.DotSettings"
    for folder in (host, personal.parent):
        folder.mkdir(parents=True)
    personal.write_text(SETTINGS.format(SEVERITY.format("InconsistentNaming", "DO_NOT_SHOW") +
                                        SEVERITY.format("UnusedField_002ECompiler", "DO_NOT_SHOW")), encoding="utf-8")
    layer = "49E95C81559A714E98A9FFF6E0254068"
    (host / "GlobalSettingsStorage.DotSettings").write_text(SETTINGS.format(
        SEVERITY.format("InconsistentNaming", "ERROR") +
        f'<s:String x:Key="{INJECTION}FileInjectedLayer/={layer}/AbsolutePath/@EntryValue">{personal}</s:String>'
        f'<s:String x:Key="{INJECTION}FileInjectedLayer/={layer}/RelativePath/@EntryValue">..\\..\\..\\Shared\\vAny\\Personal.DotSettings</s:String>'
        f'<s:Boolean x:Key="{INJECTION}FileInjectedLayer/={layer}/@KeyIndexDefined">True</s:Boolean>'
        f'<s:Boolean x:Key="{INJECTION}InjectedLayerCustomization/=File{layer}/@KeyIndexDefined">True</s:Boolean>'
        f'<s:Double x:Key="{INJECTION}InjectedLayerCustomization/=File{layer}/RelativePriority/@EntryValue">1</s:Double>'), encoding="utf-8")
    return appdata


def verify(args):
    lab = Path(tempfile.mkdtemp(prefix="royder-"))
    repo, first, second = [lab / name for name in ("repository", "first", "second")]
    if args.main_checkout:
        first = repo
    package = args.assets.resolve()
    manifest = json.loads((package / "package.json").read_text(encoding="utf-8-sig"))
    if args.catalog and json.loads(args.catalog.read_text(encoding="utf-8-sig"))["build"] != manifest["build"]:
        raise ValueError("The supplied catalog belongs to a different tools build; omit --catalog to capture a matching one.")
    primary = ["dotnet", str(args.primary.resolve())]
    config = lab / "primary.json"
    trusted_folder = lab / "trusted-folder"
    trusted_folder.mkdir()
    config.write_text(json.dumps(dict(
        port=args.port, repositories=[str(repo)], repositoryFolders=[str(trusted_folder)], catalogFile=str(lab / "catalog.json"),
        answerWithinSeconds=10 if args.check_timeout else 90, idleSeconds=60 if args.check_idle else 600,
        rider=dict(profileDirectory=str(lab / "profile"), riderHome=str(args.rider), assetsDirectory=str(package),
                   toolsBuild=manifest["build"], remoteDevPort=args.remote_port, backendMcpPort=args.backend_port)
    )), encoding="utf8")
    print("Private verification files:", lab, flush=True)
    repo.mkdir()
    command("git", "init", "-q", cwd=repo)
    command("git", "config", "user.name", "Royder specification", cwd=repo)
    command("git", "config", "user.email", "royder@localhost", cwd=repo)
    (repo / ".gitignore").write_text("bin/\nobj/\n.idea/\n")
    analyzer = lab / "generator"
    analyzer.mkdir()
    for source in ("FixtureGenerator.cs", "FixtureAnalyzer.cs"):
        shutil.copyfile(ROOT / "experiments/HeadlessRoslynPatcher/FixtureChecks" / source, analyzer / source)
    (analyzer / "Fixture.csproj").write_text(
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>'
        '<ItemGroup><Reference Include="$(MSBuildToolsPath)/Roslyn/bincore/Microsoft.CodeAnalysis.dll;'
        '$(MSBuildToolsPath)/Roslyn/bincore/Microsoft.CodeAnalysis.CSharp.dll" Private="false"/></ItemGroup></Project>')
    command("dotnet", "build", "-maxCpuCount:8", "-lowPriority", analyzer / "Fixture.csproj", "-c", "Release", "--disable-build-servers", "-p:NuGetAudit=false")
    shutil.copyfile(analyzer / "bin/Release/net10.0/Fixture.dll", repo / "Fixture.dll")
    (repo / PROJECT).write_text(
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>'
        '<ItemGroup><Analyzer Include="Fixture.dll" /></ItemGroup></Project>')
    (repo / SOLUTION).write_text('<Solution><Project Path="ManagedProbe.csproj" /></Solution>')
    (repo / SOURCE).write_text('namespace Consumers;\npublic class Caller\n{\n   public int RoundThreeAnalyzerTarget() => Shapes.RoundThreeGenerated.Twice(21);\n}\n')
    command("git", "add", ".", cwd=repo)
    command("git", "commit", "-qm", "Prepare generator fixture", cwd=repo)
    base_revision = command("git", "rev-parse", "HEAD", cwd=repo).strip()

    def checkout(path, incarnation="", restore=True):
        if path != repo:
            command("git", "worktree", "add", "--detach", path, base_revision, cwd=repo)
        probe = path / SOURCE
        marker = path.name + "Worktree" + incarnation
        probe.write_text(probe.read_text().replace("Twice(21);", f"Twice(21); // {marker}"))
        command("git", "commit", "-qam", "Distinguish this worktree's source", cwd=path)
        if restore:
            command("dotnet", "restore", path / SOLUTION, "--disable-build-servers", "-p:NuGetAudit=false")
    checkout(first)
    # Restored by the primary as the private Rider opens it, as no build has restored it.
    checkout(second, restore=False)
    if args.main_checkout:
        project_settings = repo / ".idea" / ".idea.ManagedProbe" / ".idea"
        project_settings.mkdir(parents=True)
        (project_settings / "workspace.xml").write_text(
            '<project version="4"><component name="PropertiesComponent">'
            '<property name="pilot.personal.setting" value="remember-me"/></component></project>')
        (project_settings / "vcs.xml").write_text(
            '<project version="4"><component name="VcsDirectoryMappings">'
            '<mapping directory="$PROJECT_DIR$" vcs="Git"/></component></project>')
        personal_layer = repo / (SOLUTION + ".DotSettings.user")
        personal_layer.write_text('<wpf:ResourceDictionary xmlns:wpf="http://schemas.microsoft.com/winfx/2006/xaml/presentation" />')
        def idea_files():
            return {str(file.relative_to(repo)): (hashlib.sha256(file.read_bytes()).hexdigest(), file.stat().st_mtime_ns)
                    for file in [personal_layer, *(repo / ".idea").rglob("*")] if file.is_file()}
        before_settings = idea_files()
    if args.catalog:
        shutil.copyfile(args.catalog, lab / "catalog.json")
    elif args.capture_port:
        command(*primary, "capture-catalog", args.capture_port, manifest["build"], lab / "catalog.json")
    else:
        command(*primary, "prepare-catalog", config, first / SOLUTION)

    url = f"http://127.0.0.1:{args.port}"
    def request(method, params=None):
        data = json.dumps(dict(jsonrpc="2.0", id=1, method=method, params=params or {})).encode()
        req = urllib.request.Request(url, data=data, headers={"Content-Type":"application/json"})
        response = json.load(HTTP.open(req, timeout=145))
        if "error" in response:
            raise AssertionError(response["error"])
        return response["result"]

    def tool(name, args):
        # The primary answers a call to a solution still opening within its deadline, saying so: retry it, as an agent
        # does. Four minutes covers a cold open on an idle machine many times over.
        end = time.monotonic() + 240
        while True:
            result = request("tools/call", dict(name=name, arguments=args))
            if not (result.get("isError") and "still opening" in result["content"][0]["text"]) or time.monotonic() > end:
                break
            time.sleep(5)
        assert not result.get("isError"), result
        return result["content"][0]["text"]

    def listing():
        return {Path(row["path"]) for row in json.loads(tool("list_solutions", {}))["solutions"]}

    def generated(tree, incarnation=""):
        # First tool call names a file and a use of the generated method. A false ready signal fails this assertion.
        line = (tree / SOURCE).read_text().splitlines()[3]
        answer = tool("find_usages", dict(filePath=str(tree / SOURCE), line=4, column=line.index("Twice")+1))
        # Since 2026-11-26 a generated file is named by its generator and hint name, as Rider holds it with no path.
        declared = "declared: [generated by FixtureGenerator] RoundThreeGenerated.g.cs"
        assert declared in answer and "1 usage" in answer.lower() and tree.name + "Worktree" + incarnation in answer, answer
        return answer

    profile = lab / "profile"
    def generation():
        current = Path(json.loads((profile/"current.json").read_text(encoding="utf-8-sig")))
        environment = json.loads((current/"plan.json").read_text(encoding="utf-8-sig"))["environment"]
        assert environment.get("DOTNET_ADD_GLOBAL_TOOLS_TO_PATH") == "false", "A private SDK home must opt out of user PATH registration."
        state = json.loads((current/"state.json").read_text(encoding="utf-8-sig"))
        return current, state["hostProcess"]["pid"]

    def alive(pid):
        listed = subprocess.run(["tasklist", "/FI", f"PID eq {pid}", "/NH", "/FO", "CSV"], capture_output=True, text=True).stdout
        return f'"{pid}"' in listed

    def closed(solution):
        # close_worktree answers Still closing by its deadline, and Closed only once the solution's backend has exited:
        # on 2026-11-24 it answered nothing within the client's 60 seconds, of closes that had freed the folder.
        key = hashlib.sha256(str(solution).upper().encode()).hexdigest().upper()
        identity = generation()[0] / ("opened-" + key + ".json")
        backend = json.loads(identity.read_text(encoding="utf-8-sig"))["Process"]["Pid"] if identity.exists() else None
        end = time.monotonic() + 240
        while (text := tool("close_worktree", dict(solutionPath=str(solution)))).startswith("Still closing") and time.monotonic() < end:
            time.sleep(2)
        assert text.startswith("Closed") or text.startswith("Nothing to close"), text
        assert backend is None or not alive(backend), f"close_worktree answered {text!r} while backend {backend} still ran"
        return text

    def failed_open():
        # Leave the first worktree serving. Reopen the second after a successful close so its old receipt
        # cannot stand in for the new backend. This time there is no port for the new MCP server.
        generated(first)
        generated(second)
        solution = second / SOLUTION
        assert closed(solution).startswith("Closed")
        run, jvm = generation()

        def backend_pids():
            state = json.loads((run / "state.json").read_text(encoding="utf-8-sig"))
            return {it["pid"] for it in state["members"] if it["name"] == "Rider.BackendHost"}

        siblings = backend_pids()
        assert len(siblings) == 1, siblings
        key = hashlib.sha256(str(solution).upper().encode()).hexdigest().upper()
        def reserve(port):
            reserved = ports.enter_context(socket.socket())
            reserved.setsockopt(socket.SOL_SOCKET, socket.SO_EXCLUSIVEADDRUSE, 1)
            reserved.bind(("127.0.0.1", port))
            return reserved

        warm = dict(name="warm_worktree", arguments=dict(solutionPath=str(solution)))
        with ExitStack() as ports, concurrent.futures.ThreadPoolExecutor(1) as pool:
            for port in range(args.backend_port + 2, args.backend_port + 9):
                reserve(port)
            last = reserve(args.backend_port + 9)
            rejected = request("tools/call", warm)
            assert rejected.get("isError") and "backend ports" in rejected["content"][0]["text"], rejected
            assert backend_pids() == siblings
            last.close()

            # Take the last port after the primary checks it. SharedRiderHost.Acquire waits for exclusive
            # access to this file after WorktreeJournal.Opening, before the JVM sees the open request.
            journal = profile / "worktrees.json"
            previous_size = journal.stat().st_size
            with (profile / "manager-operation.lock").open("rb"):
                opening = pool.submit(request, "tools/call", warm)
                wait_until(lambda: journal.stat().st_size > previous_size, 30, "the second open to enter the journal")
                reserve(args.backend_port + 9)
            wait_until(lambda: (run / f"project-{key}.etag").exists(), 90, "the JVM to open the second solution")
            failed, = wait_until(lambda: backend_pids() - siblings, 60, "the second backend to start")
            assert not (run / f"opened-{key}.json").exists()
            # Cancel the same wait the four-minute open deadline cancels.
            assert closed(solution).startswith("Closed")
            assert opening.result()["isError"], "A backend without a port answered the warm-up"
            receipt = json.loads((run / f"closing-{key}.json").read_text(encoding="utf-8-sig"))
            assert receipt["Process"]["Pid"] == failed and not alive(failed), receipt
            assert backend_pids() == siblings and generation() == (run, jvm)
            generated(first)
        generated(second)
        assert generation() == (run, jvm)
        print("PASS: the failed open released only its own backend and the same JVM reopened the solution", flush=True)

    environment = None
    if args.check_timeout or args.check_close_during_call or args.check_dialog:
        # The private Rider inherits it: a call may then hold Rider's main thread, and have a shorter timeout, by its _meta.
        environment = dict(os.environ, DOTNET_ANALYSIS_AND_REFACTORING_MCP_FAULTS_FOR_SPECIFICATIONS="allowed")
    if args.check_global_settings:
        # The primary's private Rider takes the everyday Rider's global settings from the APPDATA it runs with.
        environment = dict(environment or os.environ, APPDATA=str(everyday_settings(lab / "appdata", args.rider)))
        (first / "SettingsProbe.cs").write_text("namespace Consumers;\npublic class SettingsProbe\n{\n   int unused_field;\n}\n")
    if args.check_dialog:
        environment["ROYDER_SHOW_DIALOG_FOR_SPECIFICATIONS"] = "true"
    logs = []
    def serve(settings, name):
        logs.append((lab / name).open("w", encoding="utf8"))
        return subprocess.Popen(primary + ["serve", str(settings)], stdout=logs[-1], stderr=subprocess.STDOUT, env=environment)
    proc = serve(config, "primary.log")
    primaries = [proc]
    listening = False

    def handed_over_with_calls_throughout():
        # At an install the primary hands its port to the next one, with the MCP session its clients hold. Until
        # 2026-11-28 it stopped first, and the port refused connections meanwhile: Claude Code then drops Royder's
        # tools. The successor opens a project only once its predecessor's private Rider, which holds the ports, has
        # stopped. Calls on new connections and on one kept alive go on throughout.
        nonlocal proc, profile
        generated(first)
        predecessor_run = generation()[0]
        successor_profile = lab / "profile-successor"
        successor_config = lab / "primary-successor.json"
        settings = json.loads(config.read_text(encoding="utf8"))
        settings["rider"]["profileDirectory"] = str(successor_profile)
        successor_config.write_text(json.dumps(settings), encoding="utf8")
        session = HTTP.open(url + "/health", timeout=10).headers["Mcp-Session-Id"]
        calling, failures, servers = threading.Event(), [], []
        def on_new_connections():
            while not calling.is_set():
                try:
                    answer = json.load(HTTP.open(urllib.request.Request(url + "/health", headers={"Mcp-Session-Id": session}), timeout=30))
                    if not servers or servers[-1] != answer["primary"]["processId"]:
                        servers.append(answer["primary"]["processId"])
                except Exception as error:
                    failures.append("health: " + repr(error))
                time.sleep(.02)
        def on_a_connection_kept_alive():
            connection = http.client.HTTPConnection("127.0.0.1", args.port, timeout=30)
            body = json.dumps(dict(jsonrpc="2.0", id=1, method="tools/list", params={}))
            while not calling.is_set():
                try:
                    connection.request("POST", "/", body, {"Content-Type": "application/json", "Mcp-Session-Id": session})
                    response = connection.getresponse()
                    response.read()
                    assert response.status == 200, f"HTTP {response.status}"
                except Exception as error:
                    failures.append("tools/list on a connection kept alive: " + repr(error))
                    connection.close()
                time.sleep(.3)
        callers = [threading.Thread(target=it) for it in (on_new_connections, on_a_connection_kept_alive)]
        for caller in callers:
            caller.start()
        try:
            time.sleep(1)
            predecessor = proc
            proc = serve(successor_config, "primary-successor.log")
            primaries.append(proc)
            wait_until(lambda: servers and servers[-1] == proc.pid, 30, "the successor to serve the port")
            profile = successor_profile
            # Its predecessor is still stopping: the successor waits for its private Rider before it opens the project.
            generated(first)
            assert predecessor.poll() is not None, "The successor opened a project while its predecessor's private Rider ran"
            time.sleep(2)
        finally:
            calling.set()
            for caller in callers:
                caller.join()
        assert not failures, failures[:5]
        assert servers == [predecessor.pid, proc.pid], f"Served by {servers}, not by {predecessor.pid} and then {proc.pid}"
        assert predecessor.returncode == 0, f"The predecessor exited {predecessor.returncode}"
        stopped = json.loads((predecessor_run / "state.json").read_text(encoding="utf-8-sig"))
        assert stopped["phase"] == "Stopped" and not stopped["jobRemaining"], stopped
        assert closed(first / SOLUTION).startswith("Closed")

    def stopped_with_an_event_stream_open():
        # Each Claude Code session holds an event stream open. Until 2026-11-27 a graceful stop waited out its three
        # minutes' timeout for them, and the port refused every connection meanwhile: an agent that called then lost
        # Royder's tools.
        stream = HTTP.open(urllib.request.Request(url, headers={"Accept": "text/event-stream"}), timeout=30)
        assert stream.readline().startswith(b": connected"), "The primary opened no event stream"
        started = time.monotonic()
        command(*primary, "stop", config)
        proc.wait(timeout=200)
        took = time.monotonic() - started
        stream.close()
        assert took < 20, f"The primary took {took:.0f} s to stop with a client's event stream open"

    def restores_left_to_the_checkouts_builds(run):
        # Since 2026-12-08 the private Rider restores nothing itself: its restores rewrote a checkout's
        # project.assets.json and nuget.g.props, as it opened a solution and whenever a build's restore changed them,
        # while the checkout's own build read them. The primary restored the second worktree, which nothing had, before
        # Rider opened it, and Rider leaves a project's new package to the checkout's builds.
        def backend_logs():
            return "".join(log.read_text(errors="replace") for log in (run / "log").glob("backend.*.log"))
        assert (second / "obj/project.assets.json").exists(), "The primary didn't restore a worktree no build had restored"
        assert backend_logs().count("Skip restore NuGet packages during solution") >= 2, "The private Rider restored a solution as it opened it"
        enqueued = "enqueue restore for ManagedProbe"
        before = backend_logs().count(enqueued)
        project = first / PROJECT
        project.write_text(project.read_text().replace("</Project>", '<ItemGroup><PackageReference Include="Royder.RestoreProbe" Version="1.0.0" /></ItemGroup></Project>'))
        try:
            # The private Rider took in no change to the project file within 90 seconds by itself: its reload is asked for.
            tool("reload_projects", dict(filePath=str(project)))
            wait_until(lambda: backend_logs().count(enqueued) > before, 60, "Rider to see a new package in the project")
            time.sleep(10)
        finally:
            command("git", "checkout", "--", PROJECT, cwd=first)
            tool("reload_projects", dict(filePath=str(project)))
        assert "Restoring packages in solution" not in backend_logs(), "The private Rider restored a solution itself"
        print("PASS: the primary restored a worktree no build had restored, and the private Rider restored nothing", flush=True)

    def healthy():
        if proc.poll() is not None:
            raise AssertionError("Primary exited during startup: " + (lab / "primary.log").read_text(errors="replace")[-1200:])
        return HTTP.open(url+"/health", timeout=2).status == 200

    try:
        wait_until(healthy, 45, "the standalone listener")
        listening = True
        assert not listing()
        names = {tool["name"] for tool in request("tools/list")["tools"]}
        assert {"find_usages", "warm_worktree", "close_worktree"} <= names
        # Until 2026-11-26 a file in a repository the settings don't name got only "Path is outside open solutions".
        stray = lab / "untrusted-repository"
        command("git", "init", "-q", stray)
        (stray / "Stray.cs").write_text("namespace Strays;\npublic class Stray;\n")
        refused = request("tools/call", dict(name="get_diagnostics", arguments=dict(filePath=str(stray / "Stray.cs"))))
        assert refused.get("isError") and "is in none of them: " + str(repo) in refused["content"][0]["text"], refused
        # Since 2026-11-26 a repository cloned into a folder the settings trust is trusted from the next call. With no
        # solution in it, the call gets past the trust and is refused by the solution lookup.
        late = trusted_folder / "late-repository"
        command("git", "init", "-q", late)
        (late / "Late.cs").write_text("namespace Lates;\npublic class Late;\n")
        trusted = request("tools/call", dict(name="get_diagnostics", arguments=dict(filePath=str(late / "Late.cs"))))
        assert trusted.get("isError") and f"Worktree '{late}' contains" in trusted["content"][0]["text"], trusted
        if args.check_failed_open:
            failed_open()
            return lab
        if args.check_solution_choice:
            # Until 2026-11-27 the primary refused a file of a work tree with several solutions in one folder, as Compze
            # has twenty: by where the file lies, every one of them fit as well.
            many = trusted_folder / "many-solutions"
            command("git", "init", "-q", many)
            (many / ".gitignore").write_text("bin/\nobj/\n.idea/\n")
            for project in ("Listed", "Other", "Unlisted"):
                (many / project).mkdir()
                (many / project / f"{project}.csproj").write_text(
                    '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>')
                (many / project / f"{project}Type.cs").write_text(f"namespace {project};\npublic sealed class {project}Type;\n")
            def solution(name, *projects):
                (many / name).write_text("<Solution>" + "".join(f'<Project Path="{it}/{it}.csproj" />' for it in projects) + "</Solution>")
                return many / name
            everything, fewer = solution("Everything.slnx", "Listed", "Other"), solution("Fewer.slnx", "Listed")
            solution("OnlyOther.slnx", "Other")
            command("git", "add", ".", cwd=many)
            command("git", "-c", "user.name=Royder specification", "-c", "user.email=royder@localhost", "commit", "-qm", "Three solutions", cwd=many)
            command("dotnet", "restore", everything, "--disable-build-servers", "-p:NuGetAudit=false")
            def symbols(path):
                return request("tools/call", dict(name="list_symbols_in_file", arguments=dict(filePath=str(path))))
            unlisted = symbols(many / "Unlisted/UnlistedType.cs")
            assert unlisted.get("isError") and "Neither where the files lie nor their projects" in unlisted["content"][0]["text"], unlisted
            listed = many / "Listed/ListedType.cs"
            repository_solution = many / ".royder.json"
            repository_solution.write_text('{"solution": "Missing.slnx"}')
            misnamed = symbols(listed)
            assert misnamed.get("isError") and "'Missing.slnx'" in misnamed["content"][0]["text"], misnamed
            repository_solution.unlink()
            # Of the two that list its project, the one with more projects.
            assert "sealed class ListedType" in tool("list_symbols_in_file", dict(filePath=str(listed)))
            assert listing() == {everything}, listing()
            closed(everything)
            # The solution the repository names, which lists it too.
            repository_solution.write_text('{"solution": "Fewer.slnx"}')
            assert "sealed class ListedType" in tool("list_symbols_in_file", dict(filePath=str(listed)))
            assert listing() == {fewer}, listing()
            closed(fewer)
            print("PASS: the primary opens the solution that lists a file's project, or the one the repository names", flush=True)
            return lab
        if args.check_dialog:
            generated(first)
            run, pid = generation()
            log = run / "log/idea.log"
            wait_until(lambda: "Royder save prompt returned Cancel = true" in log.read_text(encoding="utf-8", errors="replace"),
                       15, "the private Rider's modal save prompt to return Cancel")
            message = "Cancelling modal dialog [Royder save prompt] Cannot save the following file Caller.cs could not be written"
            assert message in log.read_text(encoding="utf-8", errors="replace"), log
            generated(second)
            assert closed(second / SOLUTION).startswith("Closed")
            generated(first)
            assert generation() == (run, pid)
            assert log.read_text(encoding="utf-8", errors="replace").count(message) == 1, log
            print("PASS: the private Rider logged the modal prompt, returned Cancel and continued serving both worktrees", flush=True)

            source = first / SOURCE
            original = source.read_bytes()
            cancelled = request("tools/call", dict(name="rename_symbol", arguments=dict(
                filePath=str(source), line=4, column=15, newName="MustNotRun"),
                _meta={"dev.magnus.royder/holdRescanAnswersSeconds": 60, "dev.magnus.royder/timeoutSeconds": 10}))
            text = cancelled["content"][0]["text"]
            assert cancelled.get("isError") and "nothing was changed" in text and "Royder ended its private Rider" in text, cancelled
            ended = json.loads((run / "state.json").read_text(encoding="utf-8-sig"))
            assert ended["phase"] == "Stopped" and not ended["jobRemaining"] and not ended["survivors"], ended
            generated(first)
            assert generation()[0] != run and source.read_bytes() == original
            print("PASS: unanswered rescans cancelled the edit, ended the private Rider and the next call reopened the worktree", flush=True)
            return lab
        if args.check_timeout:
            source = first / SOURCE
            original = source.read_bytes()
            answer = request("tools/call", dict(name="rename_symbol", arguments=dict(
                filePath=str(source), line=2, column=14, newName="RenameMustNeverRun", dryRun=False)))
            assert answer.get("isError") and "still opening" in answer["content"][0]["text"], answer
            # Since 2026-11-24 it says how long the warm-up has run and what it waits for.
            assert "waits for" in answer["content"][0]["text"], answer
            print("Still opening:", answer["content"][0]["text"], flush=True)
            wait_until(lambda: first/SOLUTION in listing(), 150, "warm-up after the edit timed out")
            generated(first)
            assert source.read_bytes() == original and source.exists() and not (first/"RenameMustNeverRun.cs").exists()
            print("PASS: timed-out edit was never dispatched; its worktree still warmed up", flush=True)
            # On 2026-12-02 a rename hung four minutes on the private Rider's main thread, waiting for its frontend, after
            # its call had timed out; until 2026-12-03 nothing kept it from landing whenever Rider got to it. This one
            # holds the main thread as it begins, a fault the private Rider allows here, past a timeout of 20 seconds.
            ended_run = generation()[0]
            held = request("tools/call", dict(name="rename_symbol", arguments=dict(filePath=str(source), line=2, column=14, newName="HeldRenameMustNeverLand"),
                                              _meta={"dev.magnus.royder/holdTheMainThreadSeconds": 90, "dev.magnus.royder/timeoutSeconds": 20}))
            text = held["content"][0]["text"]
            assert held.get("isError") and text.startswith("Rider began this edit and is still applying it") and "Royder ends its private Rider" in text, held
            print("Still applying:", text, flush=True)
            wait_until(lambda: json.loads((ended_run/"state.json").read_text(encoding="utf-8-sig"))["phase"] == "Stopped", 90,
                       "the primary to end the private Rider still applying the edit")
            ended = json.loads((ended_run/"state.json").read_text(encoding="utf-8-sig"))
            assert not ended["jobRemaining"] and not ended["survivors"], ended
            # The primary records how the edit ended once it has looked for files written since it was sent.
            time.sleep(3)
            assert source.read_bytes() == original and not (first/"HeldRenameMustNeverLand.cs").exists()
            # The next call for the worktree opens it again, cold, and tells how the edit ended.
            reopening = request("tools/call", dict(name="find_usages", arguments=dict(filePath=str(source), line=4, column=source.read_text().splitlines()[3].index("Twice")+1)))
            told = [block["text"] for block in reopening["content"][1:]]
            assert any(it.startswith("What became of the rename_symbol call that Royder answered at") and "Royder ended its private Rider" in it
                       and "none of it landed" in it for it in told), reopening
            print("Told:", told, flush=True)
            generated(first)
            assert source.read_bytes() == original and not (first/"HeldRenameMustNeverLand.cs").exists()
            print("PASS: an edit still being applied past its timeout ended with the private Rider; none of it landed, and the next answer said so", flush=True)
            return lab
        if args.check_solution_edit:
            generated(first)
            # On 2026-11-24 the private Rider reloaded a solution that had gained a project with the projects the
            # edit touched only, and dropped the rest.
            other = first / "OtherProbe"
            other.mkdir()
            (other / "OtherProbe.csproj").write_text(
                '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>')
            (other / "Other.cs").write_text("namespace Others;\npublic sealed class Other;\n")
            command("dotnet", "restore", other / "OtherProbe.csproj", "--disable-build-servers", "-p:NuGetAudit=false")
            solution = first / SOLUTION
            solution.write_text(solution.read_text().replace("</Solution>", '<Project Path="OtherProbe/OtherProbe.csproj" /></Solution>'))
            def projects():
                answer = request("tools/call", dict(name="get_solution_structure", arguments=dict(solutionName=str(solution))))
                text = answer["content"][0]["text"]
                return {line[1:line.index("]")] for line in text.splitlines() if line.startswith("[")} if not answer.get("isError") else text
            seen = {}
            def both():
                seen["last"] = projects()
                return seen["last"] == {"ManagedProbe", "OtherProbe"}
            try:
                wait_until(both, 150, "both projects after the solution file gained one")
            except AssertionError as timeout:
                raise AssertionError(f"{timeout}. Royder listed last: {seen.get('last')}") from None
            print("PASS: a project added to the solution file joins the others", flush=True)
            return lab
        if args.check_unregistered_close:
            generated(first)
            # On 2026-11-24 git worktree remove unregistered a worktree but left its folder, which Rider's backend held,
            # and close_worktree refused the solution as in no trusted checkout.
            shutil.rmtree(repo / ".git" / "worktrees" / first.name)
            answer = request("tools/call", dict(name="close_worktree", arguments=dict(solutionPath=str(first / SOLUTION))))
            text = answer["content"][0]["text"]
            assert not answer.get("isError") and text.startswith(("Closed", "Nothing to close", "Still closing")), answer
            wait_until(lambda: not listing(), 100, "the unregistered worktree's project to close")
            shutil.rmtree(first)
            print(f"PASS: close_worktree let go of a worktree Git no longer lists: {text}", flush=True)
            return lab
        if args.check_close_during_call:
            # On 2026-12-07 the backend that served the private Rider's base port relayed every call to the other
            # worktrees' backends. Closing its worktree cut the calls it relayed: an apply_suggestions that landed was
            # answered "An existing connection was forcibly closed by the remote host". Since then the primary holds the
            # base port, and sends each call to its worktree's own backend. The second worktree opens first here, so
            # that before then its backend served the base port.
            generated(second)
            generated(first)
            run = generation()[0]
            source = first / SOURCE
            line = source.read_text().splitlines()[3]
            # A rename whose backend holds its main thread as the rename begins, a fault the private Rider allows here,
            # while the other worktree's project closes.
            calling = concurrent.futures.ThreadPoolExecutor(1)
            renaming = calling.submit(request, "tools/call", dict(name="rename_symbol", arguments=dict(
                filePath=str(source), line=4, column=line.index("RoundThreeAnalyzerTarget")+1, newName="RenamedWhileAnotherClosed"),
                _meta={"dev.magnus.royder/holdTheMainThreadSeconds": 45}))
            time.sleep(5)
            started = time.monotonic()
            print("Closing the second worktree:", closed(second / SOLUTION), f"({time.monotonic() - started:.0f} s)", flush=True)
            assert not renaming.done() or renaming.result().get("isError"), f"The rename was answered before the second worktree had closed: {renaming.result()}"
            answer = renaming.result(timeout=120)
            calling.shutdown()
            text = answer["content"][0]["text"]
            # Before 2026-12-07: "An existing connection was forcibly closed by the remote host."
            assert not answer.get("isError"), f"The rename got no real answer as the other worktree closed: {answer}"
            assert "RenamedWhileAnotherClosed" in source.read_text(), answer
            print("The rename's answer:", text[:300], flush=True)
            # Its worktree stays in use: the same backend answers its next call, opened neither again nor anew.
            generated(first)
            assert generation()[0] == run and listing() == {first/SOLUTION}
            print("PASS: a call in flight in one worktree got its real answer while another worktree's project closed", flush=True)
            return lab
        if args.check_global_settings:
            # Until 2026-11-25 the private Rider had none of the everyday Rider's global settings, nor the personal file
            # they inject: agents got warnings in its worktrees that Magnus's Rider lowers or hides.
            answer = tool("get_diagnostics", dict(filePath=str(first / "SettingsProbe.cs"), minSeverity="hint"))
            assert "error InconsistentNaming" in answer and "UnusedField.Compiler" not in answer, answer
            print("PASS: the private Rider applies the everyday global settings over the file they inject", flush=True)
            return lab
        previous = set((profile/"runs").glob("*"))
        with concurrent.futures.ThreadPoolExecutor(2) as pool:
            assert len(list(pool.map(generated, [first, first]))) == 2
        assert listing() == {first/SOLUTION}
        first_generation = generation()
        assert set((profile/"runs").glob("*")) - previous == {first_generation[0]}
        if args.main_checkout:
            # Git can replace both HEAD and the index during ordinary work; this is still the same checkout.
            command("git", "switch", "-qc", "continued-work", cwd=repo)
            command("git", "commit", "--allow-empty", "-qm", "Advance the current branch", cwd=repo)
            generated(repo)
            # Editing source remains functional even when the checkout's IntelliJ state is private.
            for old_name, new_name in [("RoundThreeAnalyzerTarget", "EditedFromHeadless"), ("EditedFromHeadless", "RoundThreeAnalyzerTarget")]:
                source = repo / SOURCE
                line = source.read_text().splitlines()[3]
                tool("rename_symbol", dict(filePath=str(source), line=4, column=line.index(old_name)+1, newName=new_name, dryRun=False))
                assert new_name in source.read_text() and old_name not in source.read_text()
            rejected = subprocess.run(primary + ["remove-worktree", str(config), str(repo)], capture_output=True, text=True)
            assert rejected.returncode and "main checkout" in rejected.stderr + rejected.stdout, rejected
            assert generation() == first_generation and listing() == {repo/SOLUTION}
            untrusted = lab / "other-repository"
            command("git", "init", "-q", untrusted)
            (untrusted / SOLUTION).write_text("<Solution/>")
            refused = request("tools/call", dict(name="warm_worktree", arguments=dict(solutionPath=str(untrusted/SOLUTION))))
            assert refused.get("isError") and listing() == {repo/SOLUTION}, refused
        generated(second)
        assert generation() == first_generation
        assert listing() == {first/SOLUTION, second/SOLUTION}
        restores_left_to_the_checkouts_builds(first_generation[0])
        # Since 2026-11-29 each row of the health says which Rider has its solution open: the hub's worktree removal has
        # Royder close only those of the private Rider.
        rows = json.load(HTTP.open(url + "/health", timeout=10))["solutions"]
        assert {(Path(row["path"]), row["openIn"]) for row in rows} == {(first/SOLUTION, "privateRider"), (second/SOLUTION, "privateRider")}, rows
        # The JVM registered B, but its open reply was lost before the client persisted the ETag.
        # The durable request ID must recover that original project even after Git removes its files.
        key = hashlib.sha256(str(second/SOLUTION).upper().encode()).hexdigest().upper()
        (first_generation[0] / ("project-" + key + ".etag")).unlink()
        command("git", "worktree", "remove", second, cwd=repo)
        wait_until(lambda: listing() == {first/SOLUTION}, 100, "external removal to close only the old project")
        generated(first)
        assert not second.exists(), "External removal recreated the worktree"
        checkout(second)
        generated(second)
        if args.check_replacement:
            command("git", "worktree", "remove", second, cwd=repo)
            checkout(second, "Replacement")
            generated(second, "Replacement")
            assert not command("git", "status", "--porcelain", cwd=second)
        command(*primary, "remove-worktree", config, second)
        assert not second.exists()
        assert listing() == {first/SOLUTION}
        assert generation() == first_generation
        generated(first)
        if args.check_idle:
            wait_until(lambda: not listing(), 100, "idle eviction")
            wait_until(lambda: json.loads((first_generation[0]/"state.json").read_text(encoding="utf-8-sig"))["phase"]=="Stopped",
                       90, "last idle project to release the JVM")
        else:
            assert closed(first/SOLUTION).startswith("Closed")
        assert not listing()
        if args.main_checkout:
            after_settings = idea_files()
            (lab / "main-settings-comparison.json").write_text(json.dumps(dict(before=before_settings, after=after_settings), indent=2))
            assert after_settings == before_settings, "The private host changed the main checkout's .idea settings"
        handed_over_with_calls_throughout()
        stopped_with_an_event_stream_open()
        print("PASS: cold catalog, concurrent first call, generated symbols, shared JVM worktrees, both removal orders, final close,"
              " a hand-over with calls throughout and a stop with an event stream open", flush=True)
    finally:
        try:
            if listening and proc.poll() is None:
                for solution in listing():
                    closed(solution)
        finally:
            for running in primaries:
                running.terminate()
                running.wait(timeout=20)
            for log in logs:
                log.close()
            for path in [second, first]:
                if (path / ".git").is_file():
                    command("git", "worktree", "remove", "--force", path, cwd=repo)
    return lab


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--assets", type=Path, required=True)
    parser.add_argument("--primary", type=Path, default=ROOT/"src/Royder.Primary/bin/Release/net11.0/Royder.Primary.dll")
    parser.add_argument("--rider", type=Path, default=Path(os.environ.get("LOCALAPPDATA",""))/"Programs/Rider")
    parser.add_argument("--port", type=int, default=24930)
    parser.add_argument("--remote-port", type=int, default=24931)
    parser.add_argument("--backend-port", type=int, default=24941)
    parser.add_argument("--capture-port", type=int)
    parser.add_argument("--catalog", type=Path, help="Previously captured catalog for this exact package build")
    parser.add_argument("--check-replacement", action="store_true", help="Immediately reuse an externally removed worktree path")
    parser.add_argument("--check-idle", action="store_true", help="Wait for the final idle solution and JVM to stop")
    parser.add_argument("--check-failed-open", action="store_true", help="Close a solution whose backend never serves, with another still open")
    parser.add_argument("--check-dialog", action="store_true", help="Verify a modal save prompt returns Cancel, then recover from unanswered rescans")
    parser.add_argument("--check-timeout", action="store_true", help="Verify a timed-out cold edit never executes, and an edit still being applied past its timeout ends with the private Rider")
    parser.add_argument("--check-solution-choice", action="store_true", help="Verify which of several solutions in one folder is opened for a file: by its project, or as the repository names")
    parser.add_argument("--check-solution-edit", action="store_true", help="Verify a project added to an open solution's file joins the others")
    parser.add_argument("--check-unregistered-close", action="store_true", help="Verify close_worktree lets go of a worktree Git no longer lists")
    parser.add_argument("--check-close-during-call", action="store_true", help="Verify a call in flight in one worktree gets its real answer while another worktree's project closes")
    parser.add_argument("--check-global-settings", action="store_true", help="Verify the private Rider applies the everyday Rider's global settings and the files they inject")
    parser.add_argument("--main-checkout", action="store_true", help="Start with the trusted main checkout; verify it can serve tools but cannot be removed")
    verify(parser.parse_args())
