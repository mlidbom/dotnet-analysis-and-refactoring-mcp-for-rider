#!/usr/bin/env python3
"""Time individual and batched renames and check for the same-file edit race.

Run against a disposable solution open in the sandbox. Give the folder of an SDK-style
project in it. The probe creates its own source file and checks its entire text on disk
as each call returns. Consecutive calls alternate long and short parameter names.

    python tests/live_batch_rename.py --solution <copy.slnx> --folder <project-folder>

A batch may stop at its time budget, about 40 seconds: the probe then checks that the
renames before the stop are on disk and the rest are not, and reports how many it did.
With --dry-run, the batches only preview, and the file never changes.
"""
import argparse
from pathlib import Path
from statistics import median
from tempfile import NamedTemporaryFile
from time import sleep

from live_edit_race import call

NOT_ATTEMPTED = 'Not attempted: the batch stopped to answer in time.'


def source(names):
    parameters = ', '.join(f'int {name}' for name in names)
    return f'internal class BatchRenameProbe\n{{\n    public int Sum({parameters}) => {" + ".join(names)};\n}}\n'


def names_for(count, round_number):
    names = [f'p{index:03}x' for index in range(count)]
    longer = [f'coordinate{index:03}x' for index in range(count)]
    return (longer, names) if round_number % 2 else (names, longer)


def measure(args, file, count, batched, round_number):
    names, longer = names_for(count, round_number)
    expected = source(names)
    elapsed = 0.0
    items = []
    for index, (old, new) in enumerate(zip(names, longer)):
        item = dict(filePath=str(file), line=3, column=expected.splitlines()[2].index(old) + 1, newName=new)
        if batched:
            items.append(item)
        else:
            answer = call(args, 'rename_symbol', dryRun=args.dry_run, **item)
            elapsed += answer.seconds
            if not args.dry_run:
                expected = expected.replace(old, new)
            verify(file, expected, answer, 1, args.dry_run)
    if not batched:
        return elapsed / count, count, 0
    answer = call(args, 'rename_symbol', renames=items, dryRun=args.dry_run)
    done = count - answer.text.count(NOT_ATTEMPTED)
    after = source(names) if args.dry_run else source(longer[:done] + names[done:])
    verify(file, after, answer, done, args.dry_run)
    if done < count:
        print(f'  stopped after {done} of {count}: {answer.text.splitlines()[-1]}', flush=True)
    return answer.seconds / max(done, 1), done, len(answer.text)


def verify(file, expected, answer, count, dry_run):
    actual = file.read_text(encoding='utf-8-sig')
    sign = 'Would rename parameter ' if dry_run else 'Renamed parameter '
    if (actual != expected or answer.text.count(sign) != count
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
    parser.add_argument('--dry-run', action='store_true', help='Preview every rename: nothing changes on disk')
    args = parser.parse_args()
    if not 1 <= args.size <= 999 or args.rounds < 1:
        parser.error('Use a size between 1 and 999, and at least one round.')
    with NamedTemporaryFile(prefix='BatchRenameProbe', suffix='.cs', dir=args.folder,
                            delete=False, mode='w', encoding='utf-8') as probe:
        probe.write(source(names_for(args.size, 0)[0]))
        file = Path(probe.name)
    try:
        ready = call(args, 'list_symbols_in_file', filePath=str(file))
        if 'BatchRenameProbe' not in ready.text or 'Sum(' not in ready.text:
            raise RuntimeError(ready.text)
        timings = {}
        turn = 0
        for round_number in range(args.rounds):
            # Reverse which mode runs first every pair, with each mode renaming in both directions.
            modes = ['single', 'batch'] if args.mode == 'both' else [args.mode]
            if round_number % 2:
                modes.reverse()
            for mode in modes:
                seconds, done, size = measure(args, file, args.size, mode == 'batch', turn)
                timings.setdefault(mode, []).append(seconds)
                answered = f', answer {size} characters, {size // max(done, 1)} a rename' if size else ''
                print(f'{mode} round {round_number + 1}: {seconds:.4f} s/rename over {done}{answered}', flush=True)
                if not args.dry_run:
                    turn += 1
                    if done < args.size:
                        # Start the next turn from the names it expects, as a full batch would have left them.
                        file.write_text(source(names_for(args.size, turn)[0]), encoding='utf-8')
                        sleep(1)
        for mode, seconds in timings.items():
            print(f'{mode}: median {median(seconds):.4f} s/rename across {len(seconds)} rounds of {args.size}')
    finally:
        file.unlink()


if __name__ == '__main__':
    main()
