// One script for two languages. The tr function gives the text of the language of the run.
// Each language has its own voice, and the speech of each language sets its own timing.
//
//   limelight render examples/languages.js --language all
//
// This example uses two Piper voices. Limelight downloads each voice on its first use, about 64 MB.
import { start, heading, theme } from "limelight/parts";

start({
  languages: ["en", "de"],
  speech: "piper",
  voices: { en: "en_US-lessac-medium", de: "de_DE-thorsten-medium" },
});

scene("languages", { title: tr({ en: "Two languages", de: "Zwei Sprachen" }) }, s => {
  heading(s, tr({ en: "One script, two languages", de: "Ein Skript, zwei Sprachen" }));
  let script, video;
  s.row({ x: s.width / 2, y: s.height / 2 + 40, gap: 120 }, row => {
    script = row.text(tr({ en: "One script", de: "Ein Skript" }), { size: 90, bold: true, fill: theme.accent, opacity: 0 });
    video = row.text(tr({ en: "Two videos", de: "Zwei Videos" }), { size: 90, bold: true, fill: theme.second, opacity: 0 });
  });
  s.wait(0.5);
  s.say(tr({
    en: "This {script} has its text in two languages.",
    de: "Dieses {script|Skript} hat seinen Text in zwei Sprachen.",
  }), { script: () => s.play(script.to({ opacity: 1 }, 0.4)) });
  s.say(tr({
    en: "The render command makes one {video} for each language.",
    de: "Der Befehl render macht ein {video|Video} für jede Sprache.",
  }), { video: () => s.play(video.to({ opacity: 1 }, 0.4)) });
  s.wait(1);
  s.waitForInput();
});
