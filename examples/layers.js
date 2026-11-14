// Layers. A node with a larger layer draws above a node with a smaller layer. An animation of the layer
// brings a node to the front or to the back.
presentation({ width: 1920, height: 1080, fps: 30, background: ["#0b1020", "#1b2a4a"] });

const colors = { text: "#ffffff", dim: "#9fb3c8", accent: "#b7f04a", second: "#3fa7d6" };

// Three cards lie one on the other. Each card goes out to the side, gets the top layer, and comes back.
scene("cards", s => {
  s.text("Layers", { x: s.width / 2, y: 130, size: 96, bold: true, fill: colors.accent });
  const line = s.text("The card at the back comes to the front.", { x: s.width / 2, y: 960, size: 46, fill: colors.dim });

  const fills = ["#27496d", "#7b2d43", "#2d6a4f"];
  const cards = ["Card one", "Card two", "Card three"].map((name, i) => {
    const card = s.group({ x: s.width / 2 - 110 + i * 110, y: s.height / 2 - 90 + i * 90 });
    card.rect({ width: 640, height: 400, radius: 28, fill: fills[i], stroke: "#ffffff", strokeWidth: 3, shadow: { y: 14, blur: 40 } });
    card.text(name, { y: -155, size: 46, bold: true, fill: colors.text });
    return card;
  });
  s.wait(1.5);

  cards.slice(0, 2).forEach((card, i) => {
    const home = s.width / 2 - 110 + i * 110;
    s.play(card.to({ x: home - 560, rotation: -8 }, 0.5));
    s.play(card.to({ layer: i + 1 }, 0));
    s.play(card.to({ x: home, rotation: 0 }, 0.5));
    s.wait(1);
  });
  s.wait(1.5);
  s.waitForInput();
});

// A moon goes around a planet. It is in front of the planet on the way to the right, and behind it on the way back.
scene("orbit", s => {
  s.text("In front, then behind", { x: s.width / 2, y: 130, size: 96, bold: true, fill: colors.accent });
  s.text("The moon changes its layer at each end of its path.", { x: s.width / 2, y: 960, size: 46, fill: colors.dim });

  s.ellipse({ x: s.width / 2, y: s.height / 2, width: 380, height: 380, fill: colors.second });
  const moon = s.ellipse({ x: s.width / 2 - 520, y: s.height / 2 + 40, width: 110, height: 110, fill: "#e8e8e8", layer: 1 });

  for (let turn = 0; turn < 2; turn++) {
    s.play(moon.to({ x: s.width / 2 + 520, y: s.height / 2 - 40, scale: 1.25 }, 1.6, "easeInOutQuad"));
    s.play(moon.to({ layer: -1 }, 0));
    s.play(moon.to({ x: s.width / 2 - 520, y: s.height / 2 + 40, scale: 0.8 }, 1.6, "easeInOutQuad"));
    s.play(moon.to({ layer: 1 }, 0));
  }
  s.wait(1.5);
  s.waitForInput();
});
