"""Works out the height map of a photographed surface from its normal map (OpenGL, tileable), needs numpy and Pillow:
python tools/height_from_normal.py Labryothek/Looks/stone_tiles_02"""
import sys
import numpy as np
from PIL import Image

name = sys.argv[1]
n = np.asarray(Image.open(name + "_normal.webp").convert("RGB"), np.float64) / 127.5 - 1
z = np.maximum(n[..., 2], 0.2)
right, down = -n[..., 0] / z, n[..., 1] / z  # how steep it is; green points up, rows go down
u = np.fft.fftfreq(n.shape[1])[None, :] * 2j * np.pi
v = np.fft.fftfreq(n.shape[0])[:, None] * 2j * np.pi
square = np.abs(u) ** 2 + np.abs(v) ** 2
square[0, 0] = 1
height = np.fft.fft2(right) * np.conj(u) + np.fft.fft2(down) * np.conj(v)
height = height / square * (square > (2 * np.pi * 2.5 / n.shape[1]) ** 2)  # slow waves are only errors that add up
height = np.fft.ifft2(height).real
low, high = np.percentile(height, (1, 99))
Image.fromarray((np.clip((height - low) / (high - low), 0, 1) * 255).astype(np.uint8)).resize((1024, 1024), Image.LANCZOS).convert("RGB").save(name + "_height.webp", quality=88, method=6)
