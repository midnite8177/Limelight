// A narrated presentation. Each say() call makes the speech of one sentence, shows it as a caption,
// and moves the cursor to the end of the sentence. The body of a say() call runs while the sentence sounds,
// and a cue in the sentence starts a function at a word.
presentation({ width: 1920, height: 1080, fps: 30, background: ["#0b1020", "#1b2a4a"], fadeIn: 0.4, fadeOut: 0.4 });

const colors = { text: "#ffffff", dim: "#9fb3c8", accent: "#b7f04a", second: "#3fa7d6", panel: ["#24365a", "#141d33"] };
const show = (node, seconds = 0.5) => node.to({ opacity: 1 }, seconds);

scene("narration", s => {
  // The music becomes quieter while a sentence sounds, and it comes back in each pause.
  s.audio("assets/tune.m4a", { loop: true, volume: 0.4, fadeIn: 1, fadeOut: 1.5 });

  const title = s.text("Narration", { x: 960, y: 220, size: 150, bold: true, gradient: [colors.accent, colors.second], gradientAngle: 0, opacity: 0, blur: 30 });
  const code = s.text('s.say("The words set the timing.", () => {\n  s.play(title.to({ opacity: 1 }, 0.8));\n});',
    { x: 380, y: 510, size: 40, mono: true, align: "left", lineHeight: 1.6, fill: "#cfe0ff", reveal: 0 });
  const panel = s.rect({ ...code.box(), width: 1260, height: 300, x: 960, radius: 24, gradient: colors.panel, shadow: { y: 20, blur: 50 }, opacity: 0 });
  const front = s.text('s.say("The words set the timing.", () => {\n  s.play(title.to({ opacity: 1 }, 0.8));\n});',
    { x: 380, y: 510, size: 40, mono: true, align: "left", lineHeight: 1.6, fill: "#cfe0ff", reveal: 0 });
  const steps = ["Speech", "Caption", "Timing"].map((label, i) => {
    const x = 560 + i * 400;
    return [
      s.rect({ x, y: 770, width: 320, height: 110, radius: 20, fill: "none", stroke: i === 2 ? colors.accent : colors.second, strokeWidth: 4, opacity: 0 }),
      s.text(label, { x, y: 770, size: 52, bold: true, opacity: 0 }),
    ];
  });

  s.wait(0.6);
  s.say("This presentation has a voice.", () => {
    s.play(title.to({ opacity: 1, blur: 0 }, 0.9, "easeOutCubic"));
  });
  s.say("One call makes the speech of a sentence.", () => {
    s.play(show(panel, 0.4));
    s.play(front.to({ reveal: 1 }, 1.6, "linear"));
  });
  // A cue in braces starts its function when the voice says that word.
  const showStep = i => () => s.play(...steps[i].map(node => show(node, 0.4)));
  s.say("The call makes the {speech}, it shows the sentence as a {caption}, and it sets the {timing} of the scene.", {
    speech: showStep(0),
    caption: showStep(1),
    timing: showStep(2),
  });
  s.say("The animations of a sentence run while the sentence sounds.", () => {
    s.play(title.to({ scale: 1.08 }, 1.2), panel.to({ y: 490 }, 1.2), front.to({ y: 490 }, 1.2));
    s.play(title.to({ scale: 1 }, 1.2), panel.to({ y: 510 }, 1.2), front.to({ y: 510 }, 1.2));
  });
  s.wait(0.6);
  s.waitForInput();
});
