#!/usr/bin/env python3
"""Watch a file on disk while Rider saves renames in it, to see what a read of it gets meanwhile, and when.

Writes a class whose method has many parameters into a project folder of a disposable solution open in the sandbox,
renames the parameters one call at a time, or as one batch, and reads the file over and over meanwhile, as Royder's own
check reads it: sharing it with writers. Each read also notes whether IntelliJ's safe write has its copy of the file,
`name~`, beside it. Then prints, against when each call began and answered:

- each read that found the file empty, or holding part of a text, and how long it stayed so;
- any read after an answer that didn't find the text that call's rename gave it, or found the copy beside it: Royder
  answered while Rider was still writing, so an agent reading the file right after the answer would get what that read
  got;
- the answers that warned that the file doesn't hold the edit's result.

    dotnet run --project tools/DotNetAnalysisAndRefactoringMcp.DevelopmentTools -- sandbox run <copy.slnx> python tests/live_save_window.py --solution <copy.slnx> --folder <project-folder>

With --deny-writers, each read also opens the file as File.ReadAllText does, sharing it only with readers, and records
when that fails because a writer holds the file. Such a read makes Rider's own save fail when it comes as the save
opens the file: on 2026-12-03 the first rename's save failed, left the copy beside the file for 42 seconds, and the
file never got the rename. So it is off by default.

With --load N, N threads write and flush files in the temporary folder meanwhile, as the disk is loaded during a full run
of the specifications: Rider's frontend writes a file it saves through to the disk, so its writes then take longer.
"""
import argparse
import ctypes
import os
import threading
import time
from collections import namedtuple
from ctypes import wintypes
from pathlib import Path
from tempfile import NamedTemporaryFile

from live_edit_race import call

GENERIC_READ = 0x80000000
FILE_SHARE_READ, FILE_SHARE_WRITE, FILE_SHARE_DELETE = 1, 2, 4
OPEN_EXISTING = 3
INVALID_HANDLE_VALUE = wintypes.HANDLE(-1).value
ERROR_SHARING_VIOLATION = 32

kernel32 = ctypes.WinDLL('kernel32', use_last_error=True)
kernel32.CreateFileW.restype = wintypes.HANDLE
kernel32.CreateFileW.argtypes = [wintypes.LPCWSTR, wintypes.DWORD, wintypes.DWORD, wintypes.LPVOID, wintypes.DWORD, wintypes.DWORD, wintypes.HANDLE]
kernel32.ReadFile.argtypes = [wintypes.HANDLE, wintypes.LPVOID, wintypes.DWORD, ctypes.POINTER(wintypes.DWORD), wintypes.LPVOID]
kernel32.CloseHandle.argtypes = [wintypes.HANDLE]

# What one read found: the file's text or why it couldn't be read, whether a writer held it (None when not asked), and
# whether safe write's copy was beside it.
Look = namedtuple('Look', 'text held copy')


def source(names, type_name):
    parameters = ', '.join(f'int {name}' for name in names)
    return f'internal static class {type_name}\n{{\n    public static int Sum({parameters}) => {" + ".join(names)};\n}}\n'


def column(text, name):
    """The 1-based column of the parameter's name on the line that declares it."""
    return text.splitlines()[2].index(f'int {name},' if f'int {name},' in text else f'int {name})') + len('int ') + 1


def read(path, share):
    """What a read of the file gets: its text, or why it couldn't be opened."""
    handle = kernel32.CreateFileW(path, GENERIC_READ, share, None, OPEN_EXISTING, 0, None)
    if handle == INVALID_HANDLE_VALUE:
        error = ctypes.get_last_error()
        return 'held by a writer' if error == ERROR_SHARING_VIOLATION else f'unopened, error {error}'
    try:
        chunks = []
        buffer = ctypes.create_string_buffer(65536)
        got = wintypes.DWORD()
        while kernel32.ReadFile(handle, buffer, len(buffer), ctypes.byref(got), None) and got.value:
            chunks.append(buffer.raw[:got.value])
        return b''.join(chunks).decode('utf-8-sig', errors='replace').replace('\r\n', '\n')
    finally:
        kernel32.CloseHandle(handle)


class Reads(threading.Thread):
    """Reads the file over and over, keeping each look that differs from the one before, with its time."""

    def __init__(self, path, deny_writers):
        super().__init__(daemon=True)
        self.path = path
        self.deny_writers = deny_writers
        self.changes = []
        self.count = 0
        self.stopping = False

    def run(self):
        last = None
        while not self.stopping:
            now = time.perf_counter()
            text = read(self.path, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE)
            held = read(self.path, FILE_SHARE_READ | FILE_SHARE_DELETE) == 'held by a writer' if self.deny_writers else None
            look = Look(text, held, os.path.exists(self.path + '~'))
            self.count += 1
            if look != last:
                self.changes.append((now, look))
                last = look


class DiskLoad(threading.Thread):
    """Writes a file of its own over and over, flushing it to the disk each time."""

    def __init__(self):
        super().__init__(daemon=True)
        self.stopping = False

    def run(self):
        block = os.urandom(4 * 1024 * 1024)
        with NamedTemporaryFile(prefix='SaveWindowLoad', delete=False) as file:
            path = file.name
        try:
            while not self.stopping:
                with open(path, 'wb') as file:
                    file.write(block)
                    file.flush()
                    os.fsync(file.fileno())
        finally:
            Path(path).unlink()


def describe_text(text, texts):
    if text == 'held by a writer' or text.startswith('unopened'):
        return text
    if text == '':
        return 'EMPTY'
    for name, whole in texts.items():
        if text == whole:
            return name
    for name, whole in texts.items():
        if whole.startswith(text):
            return f'PART of {name}: {len(text)} of {len(whole)} characters'
    nearest, same = max(((name, len(os.path.commonprefix([text, whole]))) for name, whole in texts.items()), key=lambda it: it[1])
    return f'OTHER TEXT, {len(text)} characters, as {nearest} up to character {same}: {text[same:same + 40]!r} there, {texts[nearest][same:same + 40]!r} in it'


def describe(look, texts):
    notes = (['held by a writer'] if look.held else []) + (['copy~ beside it'] if look.copy else [])
    return describe_text(look.text, texts) + ''.join(f', {note}' for note in notes)


def is_unwritten(look, texts):
    return look.text == '' or describe_text(look.text, texts).startswith('PART')


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--solution', required=True, type=lambda path: str(Path(path).resolve(strict=True)))
    parser.add_argument('--folder', required=True, type=lambda path: Path(path).resolve(strict=True))
    parser.add_argument('--url', default='http://127.0.0.1:23841/')
    parser.add_argument('--size', type=int, default=40, help='How many parameters, each renamed once')
    parser.add_argument('--batch', action='store_true', help='Rename them all in one call')
    parser.add_argument('--deny-writers', action='store_true', help='Also see when a writer holds the file: see above')
    parser.add_argument('--after', type=float, default=2.0, help='Seconds to go on reading after the last answer')
    parser.add_argument('--load', type=int, default=0, help='Threads that load the disk meanwhile: see above')
    parser.add_argument('--quiet', action='store_true', help="Print only the summary, not each change of what the reads got")
    args = parser.parse_args()

    old = [f'p{index:03}' for index in range(args.size)]
    new = [f'coordinate{index:03}' for index in range(args.size)]
    with NamedTemporaryFile(prefix='SaveWindowProbe', suffix='.cs', dir=args.folder, delete=False, mode='w', encoding='utf-8', newline='\n') as probe:
        type_name = Path(probe.name).stem
        probe.write(source(old, type_name))
        path = probe.name
    texts = {f'after rename {count}': source(new[:count] + old[count:], type_name) for count in range(args.size + 1)}
    reads = Reads(path, args.deny_writers)
    load = [DiskLoad() for _ in range(args.load)]
    calls = []
    try:
        ready = call(args, 'list_symbols_in_file', filePath=path)
        if 'Sum(' not in ready.text:
            raise RuntimeError(ready.text)
        # A batch gives each parameter where it is before the first rename; single calls, where it is when renamed.
        items = [dict(filePath=path, line=3, column=column(texts['after rename 0' if args.batch else f'after rename {index}'], name), newName=renamed)
                 for index, (name, renamed) in enumerate(zip(old, new))]
        for thread in [reads, *load]:
            thread.start()
        if args.batch:
            began = time.perf_counter()
            answer = call(args, 'rename_symbol', renames=items)
            calls.append((began, time.perf_counter(), answer.text, args.size - answer.text.count('Not attempted')))
        else:
            for index, item in enumerate(items):
                began = time.perf_counter()
                answer = call(args, 'rename_symbol', **item)
                calls.append((began, time.perf_counter(), answer.text, index + 1))
                if 'WARNING' in answer.text or 'Renamed parameter' not in answer.text:
                    break
        time.sleep(args.after)
    finally:
        for thread in [reads, *load]:
            thread.stopping = True
        for thread in [reads, *load]:
            if thread.is_alive():
                thread.join()
        Path(path).unlink()

    report(reads, calls, texts, args.quiet)


def report(reads, calls, texts, quiet):
    start = calls[0][0]
    if not quiet:
        events = [(began, 'call', f'call {number} began') for began, _, _, number in calls]
        events += [(answered, 'call', f'call {number} answered{" with a WARNING" if "WARNING" in text else ""}') for _, answered, text, number in calls]
        events += [(at, 'read', describe(look, texts)) for at, look in reads.changes]
        for at, kind, what in sorted(events):
            print(f'{">> " if kind == "call" else "   "}{(at - start) * 1000:10.1f} ms  {what}')

    ends = [until for until, _ in reads.changes[1:]] + [time.perf_counter()]
    unwritten = [(until - at) * 1000 for (at, look), until in zip(reads.changes, ends) if is_unwritten(look, texts)]
    held = [(until - at) * 1000 for (at, look), until in zip(reads.changes, ends) if look.held]
    copied = [(until - at) * 1000 for (at, look), until in zip(reads.changes, ends) if look.copy]
    late = []
    for index, (began, answered, text, number) in enumerate(calls):
        expected = texts[f'after rename {number}']
        next_began = calls[index + 1][0] if index + 1 < len(calls) else float('inf')
        at_the_answer = [(answered, look) for at, look in reads.changes if at <= answered][-1:]
        after_it = [(at, look) for at, look in reads.changes if answered < at < next_began]
        late += [(number, at - answered, describe(look, texts)) for at, look in at_the_answer + after_it
                 if look.text != expected or look.held or look.copy]
    warnings = [(number, text[text.index('WARNING'):].splitlines()[0]) for _, _, text, number in calls if 'WARNING' in text]

    print(f'{reads.count} reads, {len(reads.changes)} changes of what they found, over {len(calls)} calls')
    print(f'Found the file empty or part-written {len(unwritten)} times, the longest for {max(unwritten, default=0):.1f} ms')
    print(f'Found safe write\'s copy beside it {len(copied)} times, the longest for {max(copied, default=0):.1f} ms')
    if held or reads.deny_writers:
        print(f'Found a writer holding it {len(held)} times, the longest for {max(held, default=0):.1f} ms')
    print(f'Found other than the rename\'s text, or Rider still writing, at or after an answer: {len(late)} times')
    for number, delay, what in late[:20]:
        print(f'  call {number}: {delay * 1000:+.1f} ms after its answer: {what}')
    print(f'Answers with a WARNING: {len(warnings)}')
    for number, warning in warnings:
        print(f'  call {number}: {warning}')
    raise SystemExit(1 if late or warnings else 0)


if __name__ == '__main__':
    main()
