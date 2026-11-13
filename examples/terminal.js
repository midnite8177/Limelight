// A terminal that plays a session. The session is a list of steps: a command that the terminal types, the
// lines that a program prints, a wait, and a clear. The terminal is text, thus it is sharp at each size.
import { start, heading } from "limelight/parts";

start();

scene("terminal", { title: "A terminal" }, s => {
  s.note("The terminal types each command. Give the audience the time to read the result.");
  heading(s, "From an outline to a video");
  s.wait(0.5);
  s.terminal([
    "$ limelight outline talk.md",
    "Wrote talk.js: 6 scenes.",
    { print: "The check found no fault.", color: "#3fb950" },
    { wait: 1.5 },
    "$ limelight render talk.js",
    "Wrote talk.mp4: 1275 frames, 42.5 seconds, 6 marks.",
    { wait: 1.5 },
    { type: "limelight render talk.js --size tall" },
    "Wrote talk-1080x1920.mp4: 1275 frames, 42.5 seconds, 6 marks.",
  ], { y: s.height / 2 + 60, title: "talk", rows: 9, columns: 66, size: 36 });
  s.wait(5);
  s.waitForInput();
});
