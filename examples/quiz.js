// A quiz with a score. The state of a live presentation has variables. A key of a choice changes them,
// a text shows their value, and a jump with a condition reads them.
import { start, heading, theme } from "limelight/parts";

start({ state: { score: 0 } });

// One question: the presenter presses the key of an answer, and the correct key adds one to the score.
function question(name, title, answers, correct, next) {
  scene(name, { title }, s => {
    s.note(`The correct answer is ${correct.toUpperCase()}.`);
    heading(s, title);
    s.text("Score: {score}", { x: s.width - 240, y: 120, size: 44, fill: theme.dim, fixed: true });
    const lines = [];
    s.column({ x: s.width / 2, y: s.height / 2 + 40, gap: 44, align: "start" }, column => {
      for (const [key, text] of Object.entries(answers)) {
        lines.push(column.text(`${key.toUpperCase()}   ${text}`, { size: 60, fill: theme.text, opacity: 0 }));
      }
    });
    s.wait(0.4);
    s.stagger(0.4, ...lines.map(line => line.to({ opacity: 1 }, 0.4)));
    // The MP4 shows the answers for this time. In the live presentation, a key works before the time ends.
    s.wait(4);
    s.choice(Object.fromEntries(Object.keys(answers).map(key => [key, key === correct ? { scene: next, add: { score: 1 } } : next])));
  });
}

question("first", "Which file does Limelight read?", { a: "A slide file", b: "A script", c: "A picture" }, "b", "second");
question("second", "Which output waits for the presenter?", { a: "The live presentation", b: "The MP4" }, "a", "result");

scene("result", { title: "The result" }, s => {
  heading(s, "The result");
  const score = s.text("{score} of 2", { x: s.width / 2, y: s.height / 2 - 20, size: 220, bold: true, fill: theme.accent, opacity: 0, scale: 0.6 });
  s.play(score.to({ opacity: 1, scale: 1 }, 0.7, "spring"));
  s.wait(2);
  s.waitForInput();
  // The playback goes to the last scene only with the full score. If not, the quiz starts again.
  s.goTo("perfect", { if: { score: 2 } });
  s.setState({ score: 0 });
  s.goTo("first");
});

scene("perfect", { title: "A full score" }, s => {
  const text = s.text("Each answer was correct.", { x: s.width / 2, y: s.height / 2, size: 96, bold: true, fill: theme.accent, opacity: 0 });
  s.play(text.to({ opacity: 1 }, 0.6));
  s.wait(2);
  s.waitForInput();
});
