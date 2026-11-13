// Moves between scenes. A node with an id moves from the place of the node with the same id in the scene
// before. A scene with a transition shows its last frame together with the start of the scene that follows.
presentation({ width: 1920, height: 1080, fps: 30, background: ["#0b1020", "#1b2a4a"] });

const colors = { text: "#ffffff", dim: "#9fb3c8", accent: "#b7f04a", second: "#3fa7d6" };
const show = (node, seconds = 0.5) => node.to({ opacity: 1 }, seconds);

scene("title", s => {
  s.text("Moves", { id: "title", x: 960, y: 480, size: 220, bold: true, fill: colors.accent });
  const line = s.text("A title that stays while its scene changes.", { x: 960, y: 660, size: 52, fill: colors.dim, opacity: 0 });
  s.play(show(line));
  s.wait(2.5);
  s.waitForInput();
});

// The title has the same id, thus it moves to the top left and becomes smaller and white.
scene("shared", { transition: "push" }, s => {
  s.text("Moves", { id: "title", x: 230, y: 120, size: 72, bold: true, fill: colors.text });
  let points;
  s.column({ x: 960, y: 600, gap: 40, align: "start" }, column => {
    points = [
      "Give two nodes the same id.",
      "The node of the new scene starts at the old place.",
      "It moves to its own place in 0.6 seconds.",
    ].map(text => column.text(text, { size: 56, fill: colors.text, opacity: 0 }));
  });
  s.wait(0.6);
  s.stagger(0.5, ...points.map(point => show(point)));
  s.wait(7);
  s.waitForInput();
});

scene("push", { transition: "wipe" }, s => {
  s.text("Push", { x: 960, y: 480, size: 200, bold: true, fill: colors.second });
  s.text("The new scene pushes the old scene out.", { x: 960, y: 660, size: 52, fill: colors.dim });
  s.wait(3.5);
  s.waitForInput();
});

scene("wipe", { transition: "zoom" }, s => {
  s.text("Wipe", { x: 960, y: 480, size: 200, bold: true, fill: colors.accent });
  s.text("An edge moves from the left to the right.", { x: 960, y: 660, size: 52, fill: colors.dim });
  s.wait(3.5);
  s.waitForInput();
});

scene("zoom", { transition: "dissolve" }, s => {
  s.text("Zoom", { x: 960, y: 480, size: 200, bold: true, fill: colors.second });
  s.text("The old scene becomes larger and goes out.", { x: 960, y: 660, size: 52, fill: colors.dim });
  s.wait(3.5);
  s.waitForInput();
});

scene("dissolve", s => {
  s.text("Dissolve", { x: 960, y: 480, size: 200, bold: true, fill: colors.accent });
  s.text("The two scenes change opacity.", { x: 960, y: 660, size: 52, fill: colors.dim });
  s.wait(3.5);
  s.waitForInput();
});
