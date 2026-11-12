// A menu: the presenter selects a topic with a key, sees it, and comes back to the menu.
// The stars and the music continue through each choice and each jump.
presentation({ width: 1280, height: 720, fps: 30, background: "#00000a" });

// Each scene adds the same ambient video, thus the stars have no break between scenes.
const stars = s => s.video("assets/space.mp4", { x: 640, y: 360, width: 1280, loop: true, ambient: true, opacity: 0.6 });

scene("menu", s => {
  stars(s);
  s.audio("assets/tune.m4a", { loop: true, volume: 0.4, fadeIn: 1 });

  const title = s.text("Select a topic", { x: 640, y: 200, size: 84, bold: true, opacity: 0 });
  const items = ["1   Shapes", "2   Video", "Q   End"].map((label, i) =>
    s.text(label, { x: 640, y: 340 + i * 80, size: 48, fill: "#cfe0ff", opacity: 0 }));

  s.play(title.to({ opacity: 1 }, 0.5));
  s.play(...items.map(item => item.to({ opacity: 1 }, 0.4)));
  s.choice({ 1: "shapes", 2: "video", q: "end" });
});

scene("shapes", s => {
  stars(s);
  const dot = s.ellipse({ x: 340, y: 360, width: 200, height: 200, fill: "#ff5a5f", scale: 0 });
  const box = s.rect({ x: 940, y: 360, width: 200, height: 200, fill: "#3fa7d6", scale: 0 });
  s.play(dot.to({ scale: 1 }, 0.5, "easeOutCubic"), box.to({ scale: 1 }, 0.5, "easeOutCubic"));
  s.play(dot.to({ x: 940 }, 1.2), box.to({ x: 340, rotation: 180 }, 1.2));
  s.waitForInput();
  s.play(dot.to({ scale: 0 }, 0.3), box.to({ scale: 0 }, 0.3));
  s.goTo("menu");
});

scene("video", s => {
  stars(s);
  const clip = s.video("assets/clip.mp4", { x: 640, y: 360, width: 800, scale: 0 });
  s.play(clip.to({ scale: 1 }, 0.5, "easeOutCubic"));
  s.wait(3);
  s.play(clip.to({ scale: 0 }, 0.3));
  s.goTo("menu");
});

scene("end", s => {
  stars(s);
  const thanks = s.text("Thank you", { x: 640, y: 360, size: 120, bold: true, opacity: 0 });
  s.play(thanks.to({ opacity: 1 }, 0.6));
  s.wait(2);
});
