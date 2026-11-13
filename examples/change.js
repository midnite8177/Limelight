// A change to code: the lines that stay move, the removed lines fade out, and the new lines fade in.
presentation({ width: 1920, height: 1080, fps: 30, background: ["#0b1020", "#1b2a4a"], fadeIn: 0.4, fadeOut: 0.4 });

const before = `function frameCount(timeline) {
  const frames = timeline.duration * timeline.fps;
  return Math.round(frames);
}`;

const guard = `function frameCount(timeline) {
  if (timeline.scenes.length === 0) {
    return 0;
  }
  const frames = timeline.duration * timeline.fps;
  return Math.round(frames);
}`;

const after = `function frameCount(timeline) {
  if (timeline.scenes.length === 0) {
    return 0;
  }
  const frames = timeline.duration * timeline.fps;
  // The video is never shorter than the timeline.
  return Math.ceil(frames - 1e-6);
}`;

scene("change", s => {
  s.text("A change to code", { x: 160, y: 150, size: 80, bold: true, align: "left", gradient: ["#b7f04a", "#3fa7d6"], gradientAngle: 0 });
  s.rect({ x: 960, y: 600, width: 1640, height: 620, radius: 28, gradient: ["#1d2942", "#121a2c"], shadow: { y: 18, blur: 44 } });
  const code = s.codeChange([before, guard, after], { x: 200, y: 520, size: 40, fill: "#d6deeb" });

  s.say("This function counts the frames of a timeline.");
  s.say("A timeline with no scenes must give zero.", () => s.play(code.next(1)));
  s.say("The count must round up, thus the video is never shorter than the timeline.", () => s.play(code.next(1)));
  s.wait(1);
  s.waitForInput();
});
