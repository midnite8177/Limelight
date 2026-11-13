// Formulas in the LaTeX language. String.raw keeps each backslash of a formula as it is.
import { start, heading, theme } from "limelight/parts";

start();

scene("formula", { title: "A formula" }, s => {
  heading(s, "A formula");
  let formula, steps;
  s.column({ x: s.width / 2, y: s.height / 2 + 40, gap: 90 }, column => {
    formula = column.formula(String.raw`x = \frac{-b \pm \sqrt{b^2 - 4ac}}{2a}`, { size: 110, opacity: 0, scale: 0.8 });
    column.row({ gap: 120 }, row => {
      steps = [
        row.formula(String.raw`a = 1`, { size: 64, fill: theme.accent, opacity: 0 }),
        row.formula(String.raw`b = -3`, { size: 64, fill: theme.accent, opacity: 0 }),
        row.formula(String.raw`c = 2`, { size: 64, fill: theme.accent, opacity: 0 }),
        row.formula(String.raw`x \in \{1, 2\}`, { size: 64, fill: theme.second, opacity: 0 }),
      ];
    });
  });
  s.play(formula.to({ opacity: 1, scale: 1 }, 0.7, "easeOutBack"));
  s.wait(1);
  s.stagger(0.6, ...steps.map(step => step.to({ opacity: 1 }, 0.4)));
  s.wait(3);
  s.waitForInput();
});
