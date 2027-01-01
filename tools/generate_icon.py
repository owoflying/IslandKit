# -*- coding: utf-8 -*-
"""生成 ClassIsland+ 插件图标（深色渐变圆角方块 + 抽象岛屿/组件 + 右上角加号）。"""
import io
import math
import os
from PIL import Image, ImageDraw, ImageFilter

SIZE = 512
SS = 4  # 超采样
S = SIZE * SS

# 配色：深蓝紫渐变，与 ClassIsland 的深色主题协调
TOP = (38, 52, 104)
BOTTOM = (18, 24, 56)
ACCENT = (94, 178, 255)
ACCENT2 = (140, 120, 255)
WHITE = (240, 246, 255)

img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)

# 圆角方块背景 + 垂直渐变
radius = 112 * SS
mask = Image.new("L", (S, S), 0)
md = ImageDraw.Draw(mask)
md.rounded_rectangle([0, 0, S - 1, S - 1], radius=radius, fill=255)
grad = Image.new("RGBA", (S, S))
gd = ImageDraw.Draw(grad)
for y in range(S):
    t = y / (S - 1)
    c = tuple(int(TOP[i] + (BOTTOM[i] - TOP[i]) * t) for i in range(3)) + (255,)
    gd.line([(0, y), (S, y)], fill=c)
img.paste(grad, (0, 0), mask)

# 顶部高光（轻微弧形光带）
glow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
gld = ImageDraw.Draw(glow)
gld.ellipse([-S * 0.35, -S * 0.72, S * 1.35, S * 0.42], fill=(120, 160, 255, 60))
glow = glow.filter(ImageFilter.GaussianBlur(70 * SS))
img = Image.alpha_composite(img, glow)

# 抽象「岛屿 / 组件面板」：三条横向圆角条，长短不一，中间一条高亮
bars = [
    (0.20, 0.255, 0.625, 0.355, ACCENT2),   # x0,y0,x1,y1 (相对坐标)
    (0.20, 0.415, 0.80, 0.515, ACCENT),     # 主条：高亮
    (0.20, 0.575, 0.535, 0.675, ACCENT2),
]
bh = (bars[0][3] - bars[0][1]) * S
for x0, y0, x1, y1, col in bars:
    box = [x0 * S, y0 * S, x1 * S, y1 * S]
    d = ImageDraw.Draw(img)
    d.rounded_rectangle(box, radius=bh / 2, fill=col + (255,))

# 右侧「+」：竖直与水平圆角条，代表 Plus 增强
plus_cx, plus_cy = 0.79 * S, 0.225 * S
arm_long, arm_thick = 0.20 * S, 0.062 * S
d = ImageDraw.Draw(img)
d.rounded_rectangle([plus_cx - arm_thick / 2, plus_cy - arm_long / 2,
                     plus_cx + arm_thick / 2, plus_cy + arm_long / 2],
                    radius=arm_thick / 2, fill=WHITE + (255,))
d.rounded_rectangle([plus_cx - arm_long / 2, plus_cy - arm_thick / 2,
                     plus_cx + arm_long / 2, plus_cy + arm_thick / 2],
                    radius=arm_thick / 2, fill=WHITE + (255,))

# 左下角小圆点：呼应「组件」概念
d.ellipse([0.20 * S, 0.735 * S, 0.20 * S + 0.055 * S, 0.735 * S + 0.055 * S],
          fill=WHITE + (200,))

# 缩放到目标尺寸
img = img.resize((SIZE, SIZE), Image.LANCZOS)

out = r"D:\dsh\flying-cl+\src\ClassIslandPlus\icon.png"
buf = io.BytesIO()
img.save(buf, format="PNG", optimize=True)
data = buf.getvalue()
with open(out, "wb") as f:
    f.write(data)
print("wrote", out, len(data), "bytes")

# 同步到测试插件（其图标不重要，但保持一致性）
test_icon = r"D:\dsh\flying-cl+\tests\DependencyTestPlugin\icon.png"
with open(test_icon, "wb") as f:
    f.write(data)
print("synced", test_icon)
