#!/usr/bin/env python3
"""Time a small rename sent right after a git checkout that changes thousands of files of the open solution.

On 2026-12-03 at 06:06 UTC an agent's batch of renames right after a fast-forward of 2,519 files first had no time to
start a rename, and sent again, its first rename, of a class used in 3 files, took 62.6 s of work. This switches a
checkout of a solution of real size between its commit and a commit that changes its C# files (and optionally adds
files and changes sprojs), renames a type used in a few files at once after each switch, and renames it back. It
prints each call's steps from the sandbox's call records, and how long Rider took to take in the switch by `/health`:
indexing, and the changes the watcher holds.

Run it on a clone of its own, such as of Compze, never on a checkout anyone works in: it checks out other commits. With
the sandbox Rider, holding the sandbox turn throughout:

    git clone https://github.com/mlidbom/Compze.git %TEMP%\\large-change
    dotnet run --project tools/DotNetAnalysisAndRefactoringMcp.DevelopmentTools -- sandbox run %TEMP%\\large-change\\Compze.AllProjects.slnx \\
        python tests/live_edit_after_large_change.py --solution %TEMP%\\large-change\\Compze.AllProjects.slnx --symbol <a type's qualified name>

The large change is made with git's plumbing, as a commit beside the checkout's, without touching the working tree.
The checkout ends on its own commit again, and the commit of the large change is deleted. Until 2026-12-08 it ran on
the fixture solution's copy, which held a frozen Compze then.
"""
import argparse
import datetime
import json
import os
import pathlib
import posixpath
import subprocess
import tempfile
import threading
import time
import urllib.request

BRANCH = 'live-large-change'
CALLS = pathlib.Path(os.environ['LOCALAPPDATA']) / 'Royder' / 'sandbox' / 'calls' / 'calls.jsonl'


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--url', default='http://127.0.0.1:23841/', help='The sandbox Rider by default')
    parser.add_argument('--solution', required=True, help="Absolute path of the open solution, at its checkout's root")
    parser.add_argument('--cs', type=int, default=2108, help="How many of the checkout's C# files the large change changes")
    parser.add_argument('--new', type=int, default=0, help="How many new C# files it adds, in the folder of the checkout's first sproj")
    parser.add_argument('--projects', type=int, default=0, help="How many of the checkout's sprojs it changes")
    parser.add_argument('--rounds', type=int, default=2,
                        help='Switches there and back count as one each. With 0, only the warm-up renames run: the first '
                             'rename since Rider started, as with `sandbox run --without-caches` for a new profile')
    parser.add_argument('--no-warm-up', action='store_true', help="Don't rename once before the first switch")
    parser.add_argument('--deadline', type=float, help="The caller's deadline in seconds, as the standalone primary gives it")
    parser.add_argument('--symbol', required=True, help='The qualified name of the type to rename, and rename back: one used in a few files')
    parser.add_argument('--new-name', help='The name it is renamed to: its name and "Renamed", unless given')
    parser.add_argument('--read-file', help="A file, relative to the solution, that is read to take in pending changes: the checkout's first C# file, unless given")
    args = parser.parse_args()

    copy = pathlib.Path(args.solution).parent
    git = Git(copy)
    if git('status', '--porcelain'):
        raise SystemExit(f'{copy} has changes of its own, which the switches would lose: run this on a clone of its own.')
    args.new_name = args.new_name or args.symbol.rsplit('.', 1)[-1] + 'Renamed'
    args.read_file = args.read_file or next(it for it in git('ls-files').splitlines() if it.endswith('.cs'))
    original = git('rev-parse', 'HEAD')
    branch = git('symbolic-ref', '--short', 'HEAD')

    started = time.monotonic()
    if args.rounds > 0:
        large = make_the_large_change(git, args)
        print(f'made the large change {large[:10]} in {time.monotonic() - started:.1f}s: {args.cs} C# files changed, '
              f'{args.new} added, {args.projects} sprojs changed')

    health = HealthWatch(args.url, pathlib.Path(args.solution).stem)
    health.start()
    try:
        wait_until_settled(args, health, 'before the first switch')
        if not args.no_warm_up:
            timed_renames(args, 'warm-up')

        for round_number in range(1, args.rounds + 1):
            there = round_number % 2 == 1
            print(f'\n=== {clock()} round {round_number}: switching to {"the large change" if there else "the original commit"}')
            switched = time.monotonic()
            health.mark(f'switch {round_number}')
            git('checkout', '--quiet', '--force', large if there else branch)
            print(f'git switched in {time.monotonic() - switched:.1f}s')
            timed_renames(args, f'round {round_number}')
            wait_until_settled(args, health, f'after switch {round_number}', since=switched)
    finally:
        health.stop()
        git('checkout', '--quiet', '--force', branch)
        git('reset', '--hard', '--quiet', original)
        git('branch', '-D', '--quiet', BRANCH, check=False)


def clock():
    return time.strftime('%H:%M:%S')


def make_the_large_change(git, args):
    """A commit on BRANCH, child of HEAD, with the change, written with git's plumbing: the working tree isn't touched."""
    files = git('ls-files').splitlines()
    sources = [it for it in files if it.endswith('.cs')][:args.cs]
    all_projects = [it for it in files if it.endswith('.csproj')]
    projects = all_projects[:args.projects]
    added_folder = posixpath.join(posixpath.dirname(all_projects[0]), 'LargeChange')
    index = pathlib.Path(tempfile.mkdtemp()) / 'index'
    environment = dict(os.environ, GIT_INDEX_FILE=str(index))
    git('read-tree', 'HEAD', environment=environment)
    contents = git.contents([*sources, *projects])
    with tempfile.TemporaryDirectory() as scratch:
        entries = []
        changed = []
        for number, path in enumerate(sources):
            changed.append((path, contents[path] + f'\n// Changed by a large change, {number}.\n'.encode()))
        for path in projects:
            changed.append((path, contents[path] + b'\n<!-- Changed by a large change. -->\n'))
        for number in range(args.new):
            namespace = f'LargeChange.Added{number // 100}'
            changed.append((f'{added_folder}/Added{number}.cs',
                            f'namespace {namespace};\n\npublic static class Added{number}\n{{\n   public static int Value => {number};\n}}\n'.encode()))
        listed = pathlib.Path(scratch) / 'list'
        written = []
        for number, (path, content) in enumerate(changed):
            file = pathlib.Path(scratch) / str(number)
            file.write_bytes(content)
            written.append(str(file))
        listed.write_text('\n'.join(written) + '\n', encoding='utf-8')
        blobs = git('hash-object', '-w', '--stdin-paths', input=listed.read_bytes()).splitlines()
        for (path, _), blob in zip(changed, blobs):
            entries.append(f'100644 {blob}\t{path}')
        git('update-index', '--index-info', input=('\n'.join(entries) + '\n').encode(), environment=environment)
    tree = git('write-tree', environment=environment)
    commit = git('commit-tree', tree, '-p', 'HEAD', '-m', 'A large change, for tests/live_edit_after_large_change.py')
    git('branch', '-f', BRANCH, commit)
    return commit


def timed_renames(args, label):
    """Renames the target, and back, each at once after the one before, and prints how each went."""
    for old, new in [(args.symbol, args.new_name), (args.symbol.rsplit('.', 1)[0] + '.' + args.new_name, args.symbol.rsplit('.', 1)[1])]:
        since = time.time()
        answer = call(args, 'rename_symbol', symbolName=old, newName=new)
        first_line = answer.text.splitlines()[0] if answer.text else ''
        print(f'{clock()} {label}: rename to {new}: {answer.seconds:.1f}s, {"error: " if answer.error else ""}{first_line[:160]}')
        for record in records_since(since):
            steps = ', '.join(f'{step} {ms / 1000:.1f}s' for step, ms in record.get('steps', {}).items())
            print(f'    record: total {record["totalMs"] / 1000:.1f}s ({steps}){" ERROR" if record.get("error") else ""}')
        if answer.error or not answer.text.startswith('Renamed'):
            print('    answer: ' + answer.text.replace('\n', '\n            '))


def wait_until_settled(args, health, what, since=None, quiet_seconds=3, limit_seconds=600):
    """
    Waits until /health has said no indexing and no pending changes for `quiet_seconds`, and prints when it did. The
    watcher's changes are pending until a call takes them in: a read of one file each second takes them in.
    """
    start = since or time.monotonic()
    quiet_from = None
    next_read = 0
    while time.monotonic() - start < limit_seconds:
        state = health.latest
        if state is not None and state['pendingDiskChanges'] and time.monotonic() >= next_read:
            call(args, 'list_symbols_in_file', filePath=str(pathlib.Path(args.solution).parent / args.read_file))
            next_read = time.monotonic() + 1
        settled = state is not None and not state['indexing'] and state['pendingDiskChanges'] == 0
        if settled:
            quiet_from = quiet_from or time.monotonic()
            if time.monotonic() - quiet_from >= quiet_seconds:
                print(f'settled {what}: {quiet_from - start:.1f}s after it began')
                return
        else:
            quiet_from = None
        time.sleep(0.25)
    print(f'NOT settled {what} after {limit_seconds}s')


class HealthWatch(threading.Thread):
    """Polls /health four times a second, and prints each change of the fixture solution's indexing and pending changes."""

    def __init__(self, url, solution):
        super().__init__(daemon=True)
        self._solution = solution
        self._url = url.rstrip('/') + '/health'
        self._stop = threading.Event()
        self._origin = time.monotonic()
        self._mark = 'start'
        self.latest = None

    def mark(self, label):
        self._origin = time.monotonic()
        self._mark = label

    def stop(self):
        self._stop.set()

    def run(self):
        last = None
        while not self._stop.is_set():
            try:
                with urllib.request.urlopen(self._url, timeout=10) as response:
                    health = json.load(response)
                solution = next(it for it in health['solutions'] if it['name'] == self._solution)
                state = {'indexing': solution['indexing'], 'pendingDiskChanges': solution['pendingDiskChanges']}
            except Exception as failure:
                state = {'indexing': None, 'pendingDiskChanges': None, 'failure': str(failure)[:80]}
            self.latest = state
            shown = (state['indexing'], min(state['pendingDiskChanges'] or 0, 1), state.get('failure'))
            if shown != last:
                print(f'    health {time.monotonic() - self._origin:6.1f}s after {self._mark}: {state}')
                last = shown
            time.sleep(0.25)


class Answer:
    def __init__(self, text, seconds, error):
        self.text = text
        self.seconds = seconds
        self.error = error


def call(args, name, **arguments):
    params = {'name': name, 'arguments': dict(arguments, solutionName=args.solution)}
    if args.deadline is not None:
        params['_meta'] = {'dev.magnus.royder/answerWithinSeconds': args.deadline}
    request = urllib.request.Request(args.url, json.dumps({'jsonrpc': '2.0', 'id': 1, 'method': 'tools/call', 'params': params}).encode(),
                                     {'Content-Type': 'application/json'})
    started = time.monotonic()
    with urllib.request.urlopen(request, timeout=200) as response:
        result = json.load(response)
    seconds = time.monotonic() - started
    if 'error' in result:
        return Answer(result['error'].get('message', str(result['error'])), seconds, True)
    return Answer('\n'.join(item.get('text', '') for item in result['result']['content']), seconds, result['result'].get('isError', False))


def records_since(since):
    """The sandbox's call records of calls that began after `since`, a time.time()."""
    if not CALLS.exists():
        return []
    records = []
    for line in CALLS.read_text(encoding='utf-8').splitlines():
        record = json.loads(line)
        began = datetime.datetime.fromisoformat(record['time'].rstrip('Z')[:26]).replace(tzinfo=datetime.timezone.utc)
        if began.timestamp() >= since - 0.5:
            records.append(record)
    return records


class Git:
    def __init__(self, folder):
        self._folder = folder

    def __call__(self, *arguments, input=None, environment=None, check=True):
        done = subprocess.run(['git', '-C', str(self._folder), *arguments], input=input, capture_output=True, env=environment)
        if check and done.returncode != 0:
            raise SystemExit(f'git {" ".join(arguments)} failed: {done.stderr.decode(errors="replace")}')
        return done.stdout.decode('utf-8', errors='replace').strip()

    def contents(self, paths):
        """The bytes of each of `paths` at HEAD, by its path, read with one `git cat-file --batch`."""
        listed = ''.join(f'HEAD:{path}\n' for path in paths).encode()
        output = subprocess.run(['git', '-C', str(self._folder), 'cat-file', '--batch'], input=listed, capture_output=True, check=True).stdout
        contents = {}
        position = 0
        for path in paths:
            header_end = output.index(b'\n', position)
            size = int(output[position:header_end].split()[2])
            contents[path] = output[header_end + 1:header_end + 1 + size]
            position = header_end + 1 + size + 1
        return contents


if __name__ == '__main__':
    main()
