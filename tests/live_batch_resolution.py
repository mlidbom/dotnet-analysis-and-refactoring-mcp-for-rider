#!/usr/bin/env python3
"""Time how long a batch of renames takes to resolve its targets, by the kind of target.

A batch resolves every target up front, in one turn of Rider's main thread, before its first
rename. This sends dry-run batches whose items resolve and then fail at once, or preview, and
times them against a batch of one, for each kind of target:

- unknown:     an unqualified member name that nothing declares, which every pass scans for;
- member:      an unqualified member name the solution declares (give with --member);
- qualified:   a qualified name (give with --qualified).

    python tests/live_batch_resolution.py --solution <open .sln> --member Area --qualified Shapes.IShape.Area
"""
import argparse
from pathlib import Path

from live_edit_race import call


def timed(args, items):
    answer = call(args, 'rename_symbol', renames=items, dryRun=True)
    return answer.seconds, len(answer.text)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--solution', required=True, type=lambda path: str(Path(path).resolve(strict=True)))
    parser.add_argument('--url', default='http://127.0.0.1:23841/')
    parser.add_argument('--member', help='An unqualified member name the solution declares once')
    parser.add_argument('--qualified', help='A qualified name the solution declares')
    parser.add_argument('--size', type=int, default=50)
    args = parser.parse_args()
    kinds = {'unknown': lambda index: dict(symbolName=f'NoSuchMember{index:03}', newName='Other')}
    if args.member:
        kinds['member'] = lambda index: dict(symbolName=args.member, newName=f'Renamed{index:03}')
    if args.qualified:
        kinds['qualified'] = lambda index: dict(symbolName=args.qualified, newName=f'Renamed{index:03}')
    for kind, item in kinds.items():
        one, _ = timed(args, [item(0)])
        many, size = timed(args, [item(index) for index in range(args.size)])
        print(f'{kind}: 1 item {one:.3f} s, {args.size} items {many:.3f} s, '
              f'{(many - one) / (args.size - 1):.4f} s an item more, answer {size // args.size} characters an item', flush=True)


if __name__ == '__main__':
    main()
