// Code with syntax colors in three languages. Each block is a column with a background.
presentation({ width: 1920, height: 1080, fps: 30, background: ["#0b1020", "#1b2a4a"], fadeIn: 0.4, fadeOut: 0.4 });

const colors = { dim: "#9fb3c8", accent: "#b7f04a", second: "#3fa7d6", panel: ["#1d2942", "#121a2c"] };

const block = (parent, title, language, code) => parent.column(
  { padding: 32, gap: 20, align: "start", background: { gradient: colors.panel, radius: 20, shadow: { y: 14, blur: 36 } } },
  c => {
    c.text(title, { size: 32, bold: true, fill: colors.dim });
    c.code(code, { size: 30, language, fill: "#d6deeb" });
  });

scene("code", s => {
  s.column({ x: s.width / 2, y: s.height / 2, gap: 50 }, page => {
    page.text("Syntax colors", { size: 96, bold: true, gradient: [colors.accent, colors.second], gradientAngle: 0 });
    page.row({ gap: 36, align: "start" }, row => {
      block(row, "C#", "csharp",
        'public sealed record Mark(\n    MarkKind Kind,\n    double Time);\n\n// A frame is a function\n// of the timeline and a time.\nvar frame = renderer.Render(2.5);');
      block(row, "Python", "python",
        'def frame_count(seconds, fps):\n    """The frames of a video."""\n    return round(seconds * fps)\n\nfor mark in marks:\n    print(f"hold at {mark}")');
      block(row, "JSON", "json",
        '{\n  "kind": "hold",\n  "time": 2.5,\n  "live": true,\n  "scenes": ["intro"]\n}');
    });
  });
  s.wait(3);
  s.waitForInput();
});
