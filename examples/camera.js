// A camera that goes across a diagram. The heading is fixed, thus it stays in its place.
presentation({ width: 1920, height: 1080, fps: 30, background: "#0e1420", fadeIn: 0.4, fadeOut: 0.4 });

const colors = { panel: "#1a2333", text: "#ffffff", dim: "#9fb3c8", accent: "#b7f04a", second: "#3fa7d6" };

scene("pipeline", s => {
  s.rect({ x: 960, y: 110, width: 1920, height: 220, fill: "#0e1420", fixed: true });
  s.text("How a frame is made", { x: 110, y: 110, size: 64, bold: true, align: "left", fixed: true });

  // The diagram is larger than the frame: six steps in two rows.
  const steps = [
    ["Script", "A JavaScript file", "The author writes scenes,\nnodes and animations."],
    ["Timeline", "Data", "The script runs one time\nand records a timeline."],
    ["Renderer", "SkiaSharp", "A frame is a function of\nthe timeline and a time."],
    ["Mixer", "C#", "The mixer adds the audio\nclips on the elapsed clock."],
    ["Encoder", "ffmpeg", "The encoder writes the\nframes to an MP4."],
    ["Player", "SDL3", "The live player draws the\nframes and obeys the marks."],
  ];
  const place = i => ({ x: 500 + (i % 3) * 760, y: 520 + Math.floor(i / 3) * 620 });
  steps.forEach(([title, tool, detail], i) => {
    const { x, y } = place(i);
    s.rect({ x, y, width: 560, height: 380, radius: 24, fill: colors.panel, stroke: i % 2 ? colors.second : colors.accent, strokeWidth: 4 });
    s.text(title, { x, y: y - 110, size: 64, bold: true, fill: i % 2 ? colors.second : colors.accent });
    s.text(tool, { x, y: y - 40, size: 36, fill: colors.dim });
    s.text(detail, { x, y: y + 70, size: 36, fill: colors.text });
    if (i % 3 < 2) s.line({ x1: x + 300, y1: y, x2: x + 450, y2: y, thickness: 6, arrow: true, fill: colors.dim });
  });
  s.line({ points: [[2020, 720], [2020, 830], [500, 830], [500, 940]], thickness: 6, arrow: true, fill: colors.dim });

  // The camera shows the first row, then each step, then the full diagram.
  s.play(s.camera.to({ x: 1260, y: 520, zoom: 0.72 }, 0));
  s.wait(1.5);
  steps.forEach((step, i) => {
    s.play(s.camera.to({ ...place(i), zoom: 1.5 }, 0.9));
    s.wait(1.2);
  });
  s.play(s.camera.to({ x: 1260, y: 760, zoom: 0.68 }, 1.2));
  s.wait(1.5);
  s.waitForInput();
});
