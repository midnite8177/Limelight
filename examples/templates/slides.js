// Templates for scenes. A script imports them:
//   import { titleScene, listScene, codeScene } from "./templates/slides.js";
// Each template is a function that adds one scene to the presentation.

export const colors = {
  background: "#0e1420",
  panel: "#1a2333",
  text: "#ffffff",
  dim: "#9fb3c8",
  accent: "#b7f04a",
  second: "#3fa7d6",
};

const fades = { fadeIn: 0.35, fadeOut: 0.35 };

// A heading at the top left, with a bar in the accent color at its left.
function heading(s, text) {
  s.rect({ x: 84, y: 110, width: 8, height: 64, radius: 4, fill: colors.accent });
  return s.text(text, { x: 110, y: 110, size: 60, bold: true, align: "left", fill: colors.text });
}

// A scene with a large title and a line of text below it.
export function titleScene(name, title, subtitle) {
  scene(name, fades, s => {
    const titleText = s.text(title, { x: 960, y: 500, size: 150, bold: true, fill: colors.accent, opacity: 0 });
    const subtitleText = s.text(subtitle, { x: 960, y: 620, size: 52, fill: colors.dim, opacity: 0 });
    const rule = s.line({ x1: 660, y1: 560, x2: 1260, y2: 560, thickness: 6, fill: colors.second, progress: 0 });
    s.play(titleText.to({ opacity: 1, y: 460 }, 0.7, "easeOutCubic"));
    s.stagger(0.2, rule.to({ progress: 1 }, 0.5), subtitleText.to({ opacity: 1 }, 0.5));
    s.wait(1.5);
    s.waitForInput();
  });
}

// A scene with a heading and a list of points that come in one after the other.
export function listScene(name, title, items) {
  scene(name, fades, s => {
    heading(s, title);
    const rows = items.map((item, i) => {
      const y = 280 + i * 120;
      const dot = s.ellipse({ x: 130, y, width: 22, height: 22, fill: colors.accent, scale: 0 });
      const text = s.text(item, { x: 170, y, size: 48, align: "left", width: 1500, fill: colors.text, opacity: 0 });
      return [dot.to({ scale: 1 }, 0.3, "easeOutCubic"), text.to({ opacity: 1, x: 190 }, 0.4, "easeOutCubic")];
    });
    s.wait(0.4);
    // Each dot and each text starts 0.2 seconds after the one before it.
    s.stagger(0.2, ...rows.flat());
    s.wait(2);
    s.waitForInput();
  });
}

// A scene with a heading, a block of code at the left, and a note at the right.
export function codeScene(name, title, code, note) {
  scene(name, fades, s => {
    heading(s, title);
    const panel = s.rect({ x: 620, y: 600, width: 1040, height: 620, radius: 24, fill: colors.panel, stroke: colors.second, strokeWidth: 3, opacity: 0 });
    const text = s.text(code, { x: 150, y: 600, size: 38, mono: true, align: "left", lineHeight: 1.6, fill: "#cfe0ff", opacity: 0 });
    const arrow = s.line({ x1: 1170, y1: 600, x2: 1290, y2: 600, thickness: 6, arrow: true, fill: colors.dim, progress: 0 });
    const noteText = s.text(note, { x: 1320, y: 600, size: 44, align: "left", width: 520, fill: colors.text, opacity: 0 });
    s.play(panel.to({ opacity: 1 }, 0.4), text.to({ opacity: 1 }, 0.4).delay(0.2));
    s.play(arrow.to({ progress: 1 }, 0.4));
    s.play(noteText.to({ opacity: 1 }, 0.4));
    s.wait(2.5);
    s.waitForInput();
  });
}
