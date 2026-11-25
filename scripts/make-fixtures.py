"""Generate original synthetic SPR v2 fixtures. Contains no game assets."""
import argparse
import math
from pathlib import Path
import struct

def sprite(mode=0, size=128, performance=False):
    palette = bytearray()
    for i in range(256):
        palette.extend((min(255, i*2), min(255, 40+i), max(0, 100-i//3)))
    palette[:3] = bytes((0, 0, 0))
    palette[-3:] = bytes((255, 170, 50))
    count = 32 if performance else 2
    data = bytearray(struct.pack('<4siiifiiifiH', b'IDSP', 2, 2, mode, size/math.sqrt(2), size, size, count, 0., 0, 256))
    data.extend(palette)
    def frame(phase):
        data.extend(struct.pack('<iiii', -size//2, size//2, size, size))
        for y in range(size):
            for x in range(size):
                radius = math.hypot((x-size/2)/(size/2), (y-size/2)/(size/2))
                inside = radius < .75 + .08*math.sin(phase)
                value = 50 + (x//8+y//8+phase*12)%190
                if mode == 2:
                    value = max(0,min(255, int((.82-radius)*650)))
                elif not inside:
                    value = 255 if mode == 3 else 0
                data.append(value)
    if performance:
        for phase in range(32):
            data.extend(struct.pack('<i',0)); frame(phase)
    else:
        data.extend(struct.pack('<i',0)); frame(0)
        data.extend(struct.pack('<ii4f',1,4,.08,.20,.36,.60))
        for phase in range(1,5): frame(phase)
    return bytes(data)

if __name__ == '__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output',default='artifacts/fixtures')
    root=Path(parser.parse_args().output); root.mkdir(parents=True,exist_ok=True)
    for mode,name in enumerate(['normal','additive','index-alpha','alpha-test']):
        (root/f'{name}.spr').write_bytes(sprite(mode))
    (root/'performance-256x256x32.spr').write_bytes(sprite(size=256,performance=True))
    (root/'truncated.spr').write_bytes(sprite()[:-10])
    print('Generated 6 synthetic fixtures in the selected output directory.')
