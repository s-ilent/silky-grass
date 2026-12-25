"""Lossless index compaction for authored hero plants. No geometry or shading changes."""
import argparse
import json
from pathlib import Path

NAMES = ('English Lavender', 'Red Spider Lily')
CHANNELS = ('positions', 'normals', 'colors')


def compact(lod):
    result = {key: [] for key in CHANNELS}
    seen, remap = {}, []
    for values in zip(*(lod[key] for key in CHANNELS), strict=True):
        key = tuple(tuple(value.items()) for value in values)
        if key not in seen:
            seen[key] = len(result['positions'])
            for channel, value in zip(CHANNELS, values):
                result[channel].append(value)
        remap.append(seen[key])
    result['indices'] = [remap[index] for index in lod['indices']]
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('library', type=Path)
    args = parser.parse_args()
    for name in NAMES:
        path = args.library / (name + '.sgplant')
        data = json.loads(path.read_text())
        original = data['lods']
        data['lods'] = [compact(lod) for lod in original]
        if data['lods'] != original:
            path.write_text(json.dumps(data, separators=(',', ':'), ensure_ascii=False) + '\n')
        print(name, [(len(a['positions']),len(b['positions'])) for a,b in zip(original,data['lods'])])


if __name__ == '__main__':
    main()
