#!/usr/bin/env python3
"""Probe what Rider does with an edit that must change a read-only file, and how long its main thread stays in it.

Rider's backend asks its frontend to make each file an edit changes writable (`RiderEnsureWritableHandler.MakeWritable`),
synchronously, on its main thread. On 2026-12-02 the frontend never answered, and the backend's main thread hung there
for four minutes. A read-only file has the frontend ask the user whether to clear its read-only status. This makes a
file that uses the symbol read-only, renames the symbol by name, and reports what the call answered and when, with the
solution's health meanwhile. Run it against the sandbox Rider with a copy of the fixture solution open:

    dotnet run --project tools/DotNetAnalysisAndRefactoringMcp.DevelopmentTools -- sandbox run <copy .slnx> python tests/live_stuck_edit.py --solution <copy .slnx>

It leaves the file writable again; the rename may have landed.

On 2026-12-03 it didn't hang: the rename answered in 13 s that Rider hadn't saved the read-only file, after waiting
10 s for it, and left a copy of it named with a `~` beside it. So the specifications hold the main thread on purpose
instead (`FaultsForSpecifications`).
"""
import argparse
import json
import os
import pathlib
import stat
import threading
import time
import urllib.request


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--url', default='http://127.0.0.1:23841/', help='The sandbox Rider by default')
    parser.add_argument('--solution', required=True, help='Absolute path of the open fixture solution')
    parser.add_argument('--read-only', default='Shapes.Drawing/Drawing.cs', help='The file made read-only, relative to the solution')
    parser.add_argument('--symbol', default='Shapes.Circle')
    parser.add_argument('--new-name', default='Disk')
    parser.add_argument('--answer-within', type=float, help="Passed as the caller's answer deadline in the call's _meta")
    parser.add_argument('--watch', type=float, default=150, help='Seconds to watch for')
    args = parser.parse_args()

    read_only = pathlib.Path(args.solution).parent / args.read_only
    os.chmod(read_only, stat.S_IREAD)
    began = time.monotonic()
    answers = {}

    def rename():
        params = dict(name='rename_symbol', arguments=dict(symbolName=args.symbol, newName=args.new_name))
        if args.answer_within:
            params['_meta'] = {'dev.magnus.royder/answerWithinSeconds': args.answer_within}
        try:
            answers['rename'] = post(args.url, 'tools/call', params, 600)
        except Exception as failure:
            answers['rename'] = f'{type(failure).__name__}: {failure}'
        answers['seconds'] = time.monotonic() - began

    caller = threading.Thread(target=rename, daemon=True)
    try:
        caller.start()
        while caller.is_alive() and time.monotonic() - began < args.watch:
            try:
                rows = json.load(urllib.request.urlopen(args.url + 'health', timeout=5))['solutions']
                summary = [{key: row.get(key) for key in ('name', 'indexing', 'pendingDiskChanges', 'healthFailed') if key in row} for row in rows]
            except Exception as failure:
                summary = f'{type(failure).__name__}: {failure}'
            print(f'{time.monotonic() - began:6.1f}s health: {summary}', flush=True)
            caller.join(5)
        print(f"rename answered after {answers.get('seconds', 'no answer yet'):}: {json.dumps(answers.get('rename'))[:1500]}", flush=True)
        text = read_only.read_text(encoding='utf-8')
        print(f'{args.read_only} holds {args.new_name}: {args.new_name in text}', flush=True)
    finally:
        os.chmod(read_only, stat.S_IREAD | stat.S_IWRITE)


def post(url, method, params, timeout):
    body = json.dumps(dict(jsonrpc='2.0', id=1, method=method, params=params)).encode()
    request = urllib.request.Request(url, data=body, headers={'Content-Type': 'application/json'})
    return json.load(urllib.request.urlopen(request, timeout=timeout))


if __name__ == '__main__':
    main()
