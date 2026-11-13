presentation({ width: 1280, height: 720, fps: 30, background: "#101820" });

scene("intro", s => {
  s.note("Say the name of the tool, and that one script gives a video and a live presentation.");
  const bar = s.rect({ x: -400, y: 440, width: 640, height: 8, fill: "#ffb000" });
  const title = s.text("Limelight", { x: 640, y: 400, size: 120, opacity: 0 });
  const tagline = s.text("Presentations from a script", { x: 640, y: 500, size: 40, fill: "#9fb3c8", opacity: 0 });

  s.play(title.to({ opacity: 1, y: 340 }, 0.8, "easeOutCubic"), bar.to({ x: 640 }, 0.8, "easeOutCubic"));
  s.play(tagline.to({ opacity: 1 }, 0.5));
  s.wait(1);
  s.waitForInput();
  s.note("The title goes out. Say that the shapes come next.");
  s.play(title.to({ opacity: 0 }, 0.4), tagline.to({ opacity: 0 }, 0.4), bar.to({ scale: 0 }, 0.4));
});

scene("shapes", s => {
  s.note("The dot and the box change places. A script moves each node with one call.");
  const dot = s.ellipse({ x: 240, y: 360, width: 160, height: 160, fill: "#ff5a5f", scale: 0 });
  const box = s.rect({ x: 1040, y: 360, width: 160, height: 160, fill: "#3fa7d6", opacity: 0 });

  s.play(dot.to({ scale: 1 }, 0.5, "easeOutCubic"), box.to({ opacity: 1 }, 0.5));
  s.play(dot.to({ x: 1040 }, 1.2), box.to({ x: 240, rotation: 180 }, 1.2));
  s.waitForInput();
  s.wait(0.5);
});
