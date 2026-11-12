presentation({ width: 1280, height: 720, fps: 30, background: "#101820" });

scene("picture", s => {
  // The music continues into the next scene. The loop plays the four seconds of the file again.
  s.audio("assets/tune.m4a", { loop: true, volume: 0.6, fadeIn: 0.5, fadeOut: 1 });
  const picture = s.image("assets/title.png", { x: 640, y: 360, width: 960, opacity: 0, scale: 0.9 });
  s.play(picture.to({ opacity: 1, scale: 1 }, 0.6, "easeOutCubic"));
  s.wait(0.8);
  s.waitForInput();
  s.play(picture.to({ x: 330, y: 190, scale: 0.5 }, 0.8));
});

scene("clips", s => {
  const caption = s.text("One file, two parts", { x: 640, y: 80, size: 48, opacity: 0 });
  const full = s.video("assets/clip.mp4", { x: 340, y: 380, width: 560, scale: 0 });
  const part = s.video("assets/clip.mp4", { x: 940, y: 380, width: 560, start: 1, end: 2, loop: true, scale: 0 });

  s.play(caption.to({ opacity: 1 }, 0.4), full.to({ scale: 1 }, 0.5, "easeOutCubic"), part.to({ scale: 1 }, 0.5, "easeOutCubic"));
  s.wait(2.5);
  s.audio("assets/ding.m4a");
  s.play(part.to({ rotation: 8 }, 0.5), full.to({ rotation: -8 }, 0.5));
  s.waitForInput();
  s.wait(0.5);
});
