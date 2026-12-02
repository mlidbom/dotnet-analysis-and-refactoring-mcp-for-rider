#!/usr/bin/env python3
"""Time individual and batched renames and check for the same-file edit race.

Run against a disposable solution open in the sandbox. Give the folder of an SDK-style
project in it. The probe creates its own source file and checks its entire text on disk
as each call returns. Consecutive calls alternate long and short parameter names.

    python tests/live_batch_rename.py --solution <copy.slnx> --folder <project-folder>
"""
import argparse
from pathlib import Path
from statistics import median
from tempfile import NamedTemporaryFile
from time import sleep

from live_edit_race import call


def source(names):
    parameters = ', '.join(f'int {name}' for name in names)
    return f'internal class BatchRenameProbe\n{{\n    public int Sum({parameters}) => {" + ".join(names)};\n}}\n'


def measure(args, file, count, batched, round_number):
    names = [f'p{index:02}x' for index in range(count)]
    longer = [f'coordinate{index:02}x' for index in range(count)]
    if round_number % 2:
        names, longer = longer, names
    expected = source(names)
    elapsed = 0.0
    items = []
    for index, (old, new) in enumerate(zip(names, longer)):
        item = dict(filePath=str(file), line=3, column=expected.splitlines()[2].index(old) + 1, newName=new)
        if batched:
            items.append(item)
        else:
            answer = call(args, 'rename_symbol', **item)
            elapsed += answer.seconds
            expected = expected.replace(old, new)
            verify(file, expected, answer, 1)
    if batched:
        answer = call(args, 'rename_symbol', renames=items)
        elapsed = answer.seconds
        verify(file, source(longer), answer, count)
    return elapsed / count


def verify(file, expected, answer, count):
    actual = file.read_text(encoding='utf-8-sig')
    if (actual != expected or answer.text.count('Renamed parameter ') != count
            or 'WARNING:' in answer.text or "hadn't saved" in answer.text):
        sleep(1)
        settled = file.read_text(encoding='utf-8-sig')
        later = 'Unchanged after one second.' if settled == actual else f'After one second:\n{settled}'
        raise RuntimeError(f'{answer.text}\nExpected on disk:\n{expected}Actual:\n{actual}{later}')


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--solution', required=True, type=lambda path: str(Path(path).resolve(strict=True)))
    parser.add_argument('--folder', required=True, type=lambda path: Path(path).resolve(strict=True))
    parser.add_argument('--url', default='http://127.0.0.1:23841/')
    parser.add_argument('--mode', choices=['single', 'batch', 'both'], default='both')
    parser.add_argument('--size', type=int, default=12)
    parser.add_argument('--rounds', type=int, default=10)
    args = parser.parse_args()
    if not 1 <= args.size <= 99 or args.rounds < 1:
        parser.error('Use a size between 1 and 99, and at least one round.')
    with NamedTemporaryFile(prefix='BatchRenameProbe', suffix='.cs', dir=args.folder,
                            delete=False, mode='w', encoding='utf-8') as probe:
        probe.write(source([f'p{index:02}x' for index in range(args.size)]))
        file = Path(probe.name)
    try:
        ready = call(args, 'list_symbols_in_file', filePath=str(file))
        if 'BatchRenameProbe' not in ready.text or 'Sum(' not in ready.text:
            raise RuntimeError(ready.text)
        timings = {}
        for round_number in range(args.rounds):
            # Reverse which mode runs first every pair, with each mode renaming in both directions.
            modes = ['single', 'batch'] if args.mode == 'both' else [args.mode]
            if round_number % 2:
                modes.reverse()
            for mode_index, mode in enumerate(modes):
                turn = round_number * len(modes) + mode_index
                seconds = measure(args, file, args.size, mode == 'batch', turn)
                timings.setdefault(mode, []).append(seconds)
                print(f'{mode} round {round_number + 1}: {seconds:.4f} s/rename', flush=True)
        for mode, seconds in timings.items():
            print(f'{mode}: median {median(seconds):.4f} s/rename across {len(seconds)} rounds of {args.size}')
    finally:
        file.unlink()


if __name__ == '__main__':
    main()
