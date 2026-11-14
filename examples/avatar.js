// An avatar: a character whose mouth follows the voice. The mascot is from shapes, thus it needs no picture file.
// The voice is the Kokoro engine, thus the first run downloads the speech program and the speech model.
import { start, heading, avatar, card, theme } from "limelight/parts";

start({ speech: "kokoro", voice: "am_puck", speechRate: 150, motionBlur: true });

scene("hello", { title: "An avatar" }, s => {
  heading(s, "An avatar");
  // The avatar comes before the first sentence, because its mouth follows each sentence after it.
  const guide = avatar(s, { x: 420, y: 640, height: 520 });
  let cards;
  s.column({ x: 1260, y: 600, gap: 40, align: "start" }, column => {
    cards = [
      card(column, "The mouth", "It follows the loudness of the voice.", { opacity: 0, textWidth: 620 }),
      card(column, "The eyes", "They blink at times that look random.", { opacity: 0, color: theme.second, textWidth: 620 }),
      card(column, "The body", "It is a node: it moves, turns and jumps.", { opacity: 0, textWidth: 620 }),
    ];
  });

  s.play(guide.group.from({ y: 1400 }, 0.7, "easeOutBack"));
  s.say("Hello! I am the mascot of Limelight.", () => s.play(guide.wave()));
  // The mascot looks at a card and points at a card. It finds the place of the card in each frame.
  s.say("My {mouth} follows my voice, and my {eyes} blink.", {
    mouth: () => s.play(guide.lookAt(cards[0]), cards[0].to({ opacity: 1 }, 0.4)),
    eyes: () => s.play(guide.lookAt(cards[1]), cards[1].to({ opacity: 1 }, 0.4)),
  });
  s.say("I am a node, thus I can {point} at a thing, and I can {jump}.", {
    point: () => s.play(guide.lookAt(cards[2]), guide.pointAt(cards[2]), cards[2].to({ opacity: 1 }, 0.4)),
    jump: () => s.play(guide.rest(), guide.look(0, 0), guide.hop()),
  });
  // A costume is an event that the script sends to the character.
  s.say("I can put on a {hat}, or a pair of {glasses}.", {
    hat: () => s.play(guide.costume("hat")),
    glasses: () => s.play(guide.costume("glasses")),
  });
  s.say("With your own pictures, I am your character.", () => s.play(guide.costume("none")));
  s.wait(1);
  s.waitForInput();
});
