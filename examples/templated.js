// A presentation that uses scene templates from a shared file.
// A change to templates/slides.js changes each presentation that imports it.
import { titleScene, listScene, codeScene, colors } from "./templates/slides.js";

presentation({ width: 1920, height: 1080, fps: 30, background: colors.background });

titleScene("title", "Templates", "A scene is a function call.");

listScene("why", "Why templates", [
  "One file holds the layout and the colors of all presentations.",
  "A scene is one line in the script.",
  "A change to the template changes each scene that uses it.",
]);

codeScene("how", "How to use a template",
  'import { listScene }\n  from "./templates/slides.js";\n\nlistScene("why", "Why", [\n  "The first point.",\n  "The second point.",\n]);',
  "A template is a JavaScript function that calls scene().");

titleScene("end", "The end", "Press R in the preview to run the script again.");
