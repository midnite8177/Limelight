// A scene that stays alive while it waits for the presenter.
// Run it in the preview: the stars and the music continue at the loop and at the hold mark.
presentation({ width: 1280, height: 720, fps: 30, background: "#00000a" });

scene("flight", s => {
  // An ambient video continues to play while the playback waits at a mark.
  s.video("assets/space.mp4", { x: 640, y: 360, width: 1280, loop: true, ambient: true });
  s.audio("assets/tune.m4a", { loop: true, volume: 0.5, fadeIn: 1 });
  s.caption("A flight through the stars.");
  s.wait(1.5);

  const title = s.text("Limelight", { x: 640, y: 320, size: 140, opacity: 0, scale: 0.8 });
  const hint = s.text("Press Space", { x: 640, y: 470, size: 36, fill: "#9fb3c8", opacity: 0 });
  s.caption("The title comes in.\nThe stars and the music continue.");
  s.play(title.to({ opacity: 1, scale: 1 }, 0.8, "easeOutCubic"));

  // The hint fades in and out again and again until the presenter presses Space.
  s.loopUntilInput(() => {
    s.play(hint.to({ opacity: 1 }, 0.6));
    s.play(hint.to({ opacity: 0 }, 0.6));
  });

  s.caption("");
  s.play(title.to({ opacity: 0, scale: 1.5 }, 0.6));
  const next = s.text("The stars do not stop", { x: 640, y: 360, size: 72, opacity: 0 });
  s.play(next.to({ opacity: 1 }, 0.5));

  // A hold mark stops the timeline, but the ambient video and the music continue.
  s.waitForInput();
  s.play(next.to({ opacity: 0 }, 0.5));
});
