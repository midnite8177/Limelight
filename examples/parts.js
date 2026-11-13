// A presentation of six scenes from the library of parts. Each scene is one call.
import { start, titleScene, listScene, codeScene, diagramScene, chartScene } from "limelight/parts";

start();
titleScene("title", "Parts", "A presentation in thirty lines.");
listScene("why", "Why parts", ["Each scene is one call.", "The layout needs no pixel positions.", "One theme sets the colors and the sizes of all scenes."]);
codeScene("code", "A code scene", 'import { listScene } from "limelight/parts";\n\nlistScene("why", "Why parts", [\n  "Each scene is one call.",\n]);', { note: "The code has syntax colors." });
diagramScene("flow", "A diagram", [
  { id: "script", title: "Script", text: "A JavaScript file." },
  { id: "timeline", title: "Timeline", text: "The record of the script." },
  { id: "mp4", title: "MP4", text: "A linear video." },
  { id: "live", title: "Live", text: "A bundle for the player." },
], [["script", "timeline"], ["timeline", "live"], ["script", "mp4"]], { columns: 2 });
chartScene("bars", "A bar chart", [{ label: "720p", value: 1.2 }, { label: "1080p", value: 4.2 }, { label: "With blur", value: 14 }]);
chartScene("line", "A line chart", [{ label: "Mon", value: 3 }, { label: "Tue", value: 7 }, { label: "Wed", value: 5 }, { label: "Thu", value: 11 }], { kind: "line" });
