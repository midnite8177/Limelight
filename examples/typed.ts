// A script in TypeScript. Limelight removes the types before it runs the script, and it does not check them.
// An editor checks the types with the declarations from "limelight types -o limelight.d.ts" in this folder.
import { start, heading, theme } from "limelight/parts";

interface Step {
  label: string;
  text: string;
}

const steps: Step[] = [
  { label: "Write", text: "The editor completes each function and each option." },
  { label: "Check", text: "The editor finds a wrong option before the script runs." },
  { label: "Run", text: "Limelight removes the types and records the timeline." },
];

start();

scene("typed", { title: "A script in TypeScript" }, (s: Scene) => {
  heading(s, "A script in TypeScript");
  const cards: Group[] = [];
  s.row({ x: s.width / 2, y: s.height / 2 + 40, gap: 50 }, (row: Group) => {
    for (const step of steps) {
      cards.push(row.column({ padding: 44, gap: 24, align: "start", background: { gradient: theme.panel, radius: 24 }, opacity: 0 }, (card: Group) => {
        card.text(step.label, { size: 64, bold: true, fill: theme.accent });
        card.text(step.text, { size: 38, width: 420, align: "left", fill: theme.text });
      }));
    }
  });
  s.wait(0.4);
  s.stagger(0.5, ...cards.map((card: Group) => card.to({ opacity: 1 }, 0.5)));
  s.wait(9);
  s.waitForInput();
});
