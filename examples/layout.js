// A scene with no pixel position for its content: rows, columns and a grid place each node.
presentation({ width: 1920, height: 1080, fps: 30, background: ["#0b1020", "#1b2a4a"], fadeIn: 0.4, fadeOut: 0.4 });

const colors = { text: "#ffffff", dim: "#9fb3c8", accent: "#b7f04a", second: "#3fa7d6", panel: ["#24365a", "#141d33"] };

// A card: a column with a background, a title, a line of detail and a small tag.
const card = (parent, title, detail, tag, color) => parent.column(
  { padding: 36, gap: 18, align: "start", opacity: 0, background: { gradient: colors.panel, radius: 24, stroke: color, strokeWidth: 3, shadow: { y: 16, blur: 40 } } },
  c => {
    c.text(title, { size: 54, bold: true, fill: color });
    c.text(detail, { size: 34, fill: colors.text, width: 380, align: "left" });
    c.row({ padding: 10, background: { fill: color, radius: 10 } }, r => r.text(tag, { size: 26, bold: true, fill: "#0b1020" }));
  });

scene("layout", s => {
  const cards = [];
  const page = s.column({ x: s.width / 2, y: s.height / 2, gap: 60 }, page => {
    page.text("Layout", { size: 110, bold: true, gradient: [colors.accent, colors.second], gradientAngle: 0 });
    page.row({ gap: 40, align: "start" }, row => {
      cards.push(card(row, "Row", "The nodes go side by side, with a gap.", "s.row()", colors.accent));
      cards.push(card(row, "Column", "The nodes go one below the other. This text is longer, thus this card is taller.", "s.column()", colors.second));
      cards.push(card(row, "Grid", "The nodes go in rows of columns.", "s.grid()", colors.accent));
    });
    page.text("No node in this scene has an x or a y.", { size: 40, fill: colors.dim });
  });

  s.wait(0.4);
  s.stagger(0.35, ...cards.map(c => c.to({ opacity: 1 }, 0.5)));
  s.wait(2.5);
  s.waitForInput();
});
