#!/usr/bin/env python3
"""Convert saved prototype numerical profiles to the C# replay format (numpy).
No disc/media access. Expected pairs and title measurements come from result.json.
Usage: export.py measurements-directory output.bin
"""
import json, struct, sys
from pathlib import Path
import numpy as np
root, target = Path(sys.argv[1]), Path(sys.argv[2])
files = sorted(root.glob('*/result.json'))
with target.open('wb') as out:
    def integer(n): out.write(struct.pack('<i', n))
    def number(n): out.write(struct.pack('<d', n))
    def pair(p):
        integer(-1 if p is None else p[0]); integer(-1 if p is None else p[1])
    integer(len(files))
    for path in files:
        result=json.loads(path.read_text()); samples=[s for s in result['samples'] if (path.parent/f"{s['index']:03}.npz").exists()]
        integer(len(samples))
        for s in samples:
            with np.load(path.parent/f"{s['index']:03}.npz") as p:
                integer(s['w']);integer(s['h']);number(s['sar']);number(s['coded']);integer(len(p['row_bands']))
                for rows,cols in zip(p['row_bands'],p['col_bands']):
                    out.write(rows.astype('<f8').tobytes());out.write(cols.astype('<f8').tobytes())
                pair(s['pairs']['x']);pair(s['pairs']['y'])
        expected=result['comparison']['paired_legacy_width']
        integer(0 if expected is None else 1)
        if expected:
            integer(expected['crop'][0]);integer(expected['crop'][1]);number(expected['ratio']);integer(expected['joint_support'])
print(f'Exported {len(files)} title profiles to {target.name}')
