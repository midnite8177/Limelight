// A character as a package. Mina is in the folder characters/mina, and a script uses her with the verbs of each
// character. The voice is the Kokoro engine, thus the first run downloads the speech program and the speech model.
import { start, heading, theme } from "limelight/parts";
import { mina } from "./characters/mina/index.js";

start({ speech: "kokoro", voice: "af_heart", speechRate: 160, motionBlur: true });

scene("mina", { title: "A character as a package" }, s => {
  heading(s, "A character as a package");
  const guide = mina(s, { x: -260, y: 640, height: 640 });
  // A ball that moves. She follows it with her eyes and her arm, because she finds its place in each frame.
  const ball = s.ellipse({ x: 1300, y: 420, width: 110, height: 110, gradient: [theme.accent, theme.second], opacity: 0 });
  const label = s.text("`guide.pointAt(ball)`", { x: 1300, y: 900, size: 44, fill: theme.dim, opacity: 0 });

  // Her group moves, and her tick makes her legs walk and her hair swing.
  s.play(guide.group.to({ x: 480 }, 2.2, "easeOutQuad"));
  s.say("Hello! I am Mina, and I am a package.", () => s.play(guide.wave()));
  s.say("My legs walk when I move, and my hair follows me.", () => {
    s.play(guide.group.to({ x: 760 }, 1.2, "easeInOutQuad"));
    s.play(guide.group.to({ x: 480 }, 1.2, "easeInOutQuad"));
  });
  s.say("I look and point at a thing, also while it {moves}.", {
    moves: () => {
      s.play(ball.to({ opacity: 1 }, 0.3), label.to({ opacity: 1 }, 0.3), guide.lookAt(ball), guide.pointAt(ball));
      s.play(ball.along([{ x: 1650, y: 250 }, { x: 1500, y: 760 }, { x: 1050, y: 640 }, { x: 1300, y: 420 }], 3.4, "easeInOutQuad"));
    },
  });
  s.say("An event from the script changes my {costume}, or my {mood}.", {
    costume: () => s.play(guide.rest(), guide.look(0, 0), guide.costume("winter")),
    mood: () => s.play(guide.emote("happy"), guide.hop()),
  });
  s.say("And my own clock gives me a life between the lines.", () => s.play(guide.costume("red")));
  s.wait(2.5);
  s.waitForInput();
});
