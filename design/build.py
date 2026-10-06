import os
here = os.path.dirname(os.path.abspath(__file__))
tpl = open(os.path.join(here, "template.html"), encoding="utf-8").read()

common = {"r-sm": "4px", "r-md": "6px", "r-lg": "8px"}

A = {
    "desk": "#3B4652", "desk-text": "#F0F3F6",
    "caption": "#202020", "frame": "#3A3A3A",
    "bg": "#202020", "card": "#272727", "surface": "#2D2D2D", "list": "#232323",
    "menu": "#2B2B2B", "input": "#1C1C1C", "input-line": "#5A5A5A",
    "border": "#383838", "border-strong": "#4A4A4A", "edge": "#383838", "edge-w": "1px",
    "text": "#F3F3F3", "text-2": "#A0A0A0", "text-3": "#5F5F5F",
    "accent": "#60CDFF", "accent-text": "#60CDFF", "on-accent": "#002A3D",
    "hover": "#363636", "hover-border": "#454545", "press": "#262626",
    "on-bg": "#173445", "on-border": "#2A607D", "on-text": "#BFEBFF",
    "track": "#454545", "thumb": "#202020", "row-sel": "#30404A",
    "sun": "#FF9B8F", "danger": "#FF9B8F",
}
B = {
    "desk": "#C9D2DB", "desk-text": "#1B2128",
    "caption": "#F7F5F2", "frame": "#D6D2CC",
    "bg": "#F7F5F2", "card": "#FFFFFF", "surface": "#FFFFFF", "list": "#FAF9F7",
    "menu": "#FFFFFF", "input": "#FFFFFF", "input-line": "#8A867F",
    "border": "#E3DFD9", "border-strong": "#C9C4BC", "edge": "#CFCAC2", "edge-w": "2px",
    "text": "#1F1D1A", "text-2": "#6B665F", "text-3": "#B3ADA4",
    "accent": "#C2410C", "accent-text": "#C2410C", "on-accent": "#FFFFFF",
    "hover": "#F3EFE9", "hover-border": "#D6D0C7", "press": "#ECE7E0",
    "on-bg": "#FBE9DF", "on-border": "#EBB89C", "on-text": "#9A3412",
    "track": "#E3DFD9", "thumb": "#FFFFFF", "row-sel": "#FBE9DF",
    "sun": "#C2410C", "danger": "#B42318",
}

SHOW = ["bg", "card", "surface", "border", "text", "text-2", "accent", "hover", "press", "on-bg", "on-text", "sun"]

def build(tokens, out, title, name, sub):
    t = dict(common); t.update(tokens)
    css = "\n".join("  --%s: %s;" % kv for kv in t.items())
    sw = "".join('<div><i style="background:%s"></i>%s<br>%s</div>' % (t[k], k, t[k]) for k in SHOW)
    html = (tpl.replace("{{TOKENS}}", css).replace("{{TITLE}}", title).replace("{{NAME}}", name)
               .replace("{{SUB}}", sub).replace("{{SWATCHES}}", sw))
    open(os.path.join(here, out), "w", encoding="utf-8").write(html)

build(A, "mockup-a.html", "DEX 시안 A", "A. 그래파이트 (차분한 다크)",
      "Win11 다크 제목 표시줄과 이어지는 무채색 + 하늘색 강조 한 가지")
build(B, "mockup-b.html", "DEX 시안 B", "B. 페이퍼 키캡 (따뜻한 라이트)",
      "미색 바탕 + 아래 테두리 2px로 키캡 느낌 + 주황 강조")
