#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-or-later
"""Render the GlideZones icon with Python's standard library."""

from pathlib import Path
import struct
import zlib


# Rounded panels drawn on a 256-unit canvas. The three panels read at tray size.
SHAPES = (
    ((12, 12, 244, 244), 54, (88, 68, 138, 255)),
    ((16, 16, 240, 240), 50, (33, 25, 57, 255)),
    ((52, 60, 117, 196), 12, (186, 158, 250, 255)),
    ((130, 60, 204, 117), 12, (255, 210, 127, 255)),
    ((130, 130, 204, 196), 12, (145, 119, 234, 255)),
)


def contains(box, radius, x, y):
    left, top, right, bottom = box
    if not (left <= x <= right and top <= y <= bottom):
        return False
    dx = x - min(max(x, left + radius), right - radius)
    dy = y - min(max(y, top + radius), bottom - radius)
    return dx * dx + dy * dy <= radius * radius


def pixel(x, y):
    for box, radius, color in reversed(SHAPES):
        if contains(box, radius, x, y):
            return color
    return (0, 0, 0, 0)


def chunk(kind, data):
    return struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data))


def render_pixels(size):
    pixels = bytearray()
    offsets = (1 / 8, 3 / 8, 5 / 8, 7 / 8)
    samples = len(offsets) ** 2
    for y in range(size):
        for x in range(size):
            colors = [pixel((x + dx) * 256 / size, (y + dy) * 256 / size)
                      for dx in offsets for dy in offsets]
            coverage = [color for color in colors if color[3]]
            if not coverage:
                pixels.extend((0, 0, 0, 0))
                continue
            pixels.extend(round(sum(c[channel] for c in coverage) / len(coverage)) for channel in range(3))
            pixels.append(round(255 * len(coverage) / samples))
    return pixels


def render_png(size, pixels):
    row_size = size * 4
    rows = b''.join(b'\x00' + pixels[offset:offset + row_size] for offset in range(0, len(pixels), row_size))
    header = struct.pack('>IIBBBBB', size, size, 8, 6, 0, 0, 0)
    return b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', header) + chunk(b'IDAT', zlib.compress(rows, 9)) + chunk(b'IEND', b'')


def render_dib(size, pixels):
    # Native 32-bit frames for small Win32 and WinForms icons.
    color_rows = bytearray()
    mask_stride = (size + 31) // 32 * 4
    mask = bytearray(mask_stride * size)
    for row in range(size):
        for column in range(size):
            offset = ((size - 1 - row) * size + column) * 4
            r, g, b, alpha = pixels[offset:offset + 4]
            color_rows.extend((b, g, r, alpha))
            if alpha == 0:
                mask[row * mask_stride + column // 8] |= 0x80 >> (column % 8)
    header = struct.pack('<IiiHHIIiiII', 40, size, 2 * size, 1, 32, 0, len(color_rows), 0, 0, 0, 0)
    return header + color_rows + mask


def main():
    resources = Path(__file__).resolve().parents[1] / 'Resources'
    sizes = (16, 20, 24, 32, 40, 48, 64, 128, 256)
    images = []
    for size in sizes:
        pixels = render_pixels(size)
        images.append(render_png(size, pixels) if size == 256 else render_dib(size, pixels))
    entries = bytearray(struct.pack('<HHH', 0, 1, len(sizes)))
    offset = 6 + 16 * len(sizes)
    for size, data in zip(sizes, images):
        dimension = size % 256  # ICO represents 256 with a zero byte.
        entries.extend(struct.pack('<BBBBHHII', dimension, dimension, 0, 0, 1, 32, len(data), offset))
        offset += len(data)
    (resources / 'GlideZones.ico').write_bytes(entries + b''.join(images))


if __name__ == '__main__':
    main()
