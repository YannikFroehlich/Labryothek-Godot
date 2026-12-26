"""Makes the quiet, colourless wood for panels, boards and handrails out of the photographed dark one; the game gives it its colours.
Python with numpy and Pillow, run from the root of the repository: python tools/calm_wood.py"""
import numpy as np
from PIL import Image

LOOKS = "Labryothek/Looks/"
wood = np.asarray(Image.open(LOOKS + "dark_wood_color.webp").convert("L").resize((1024, 1024), Image.LANCZOS)).astype(float)
ratio = np.maximum(wood, 4) / wood.mean()
calm = np.clip(0.8 * ratio ** 0.32, 0, 1) * 255  # the dark streaks nearly go, the fine grain stays
Image.fromarray(calm.astype(np.uint8)).convert("RGB").save(LOOKS + "calm_wood_color.webp", quality=90, method=6)
