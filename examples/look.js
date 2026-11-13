// Gradients, shadows, a blur of the picture below a panel, and a glow.
presentation({ width: 1280, height: 720, fps: 30, background: ["#0b1020", "#1b2a4a"], backgroundAngle: 60 });
scene("look", s => {
  s.video("assets/space.mp4", { x: 640, y: 360, width: 1280, loop: true, ambient: true, opacity: 0.6 });
  s.text("Gradients, shadows and blur", { x: 640, y: 110, size: 72, bold: true, gradient: ["#b7f04a", "#3fa7d6"], gradientAngle: 0, shadow: { y: 6, blur: 18, opacity: 0.6 } });
  s.rect({ x: 330, y: 380, width: 440, height: 300, radius: 28, gradient: ["#24365a", "#141d33"], shadow: { y: 24, blur: 50, opacity: 0.7 } });
  s.text("A card", { x: 330, y: 330, size: 56, bold: true });
  s.text("with a gradient\nand a shadow", { x: 330, y: 420, size: 34, fill: "#9fb3c8" });
  s.rect({ x: 950, y: 380, width: 440, height: 300, radius: 28, fill: "#ffffff", opacity: 0.12, backdropBlur: 28, stroke: "#ffffff", strokeWidth: 2 });
  s.text("Frosted glass", { x: 950, y: 330, size: 56, bold: true });
  s.text("The stars below\nthis panel are soft", { x: 950, y: 420, size: 34, fill: "#dfe8f5" });
  s.ellipse({ x: 640, y: 620, width: 120, height: 120, gradient: ["#ffffff", "#ffb000"], radial: true, shadow: { y: 0, blur: 60, color: "#ffb000", opacity: 0.9 } });
  s.caption("A caption box also blurs the picture below it.");
  s.wait(3);
  s.waitForInput();
});
