// A first script from outline.md. Change it as necessary.
// Each call adds one scene. The command "limelight types" shows the functions of the library of parts.
import { start, codeScene, imageScene, listScene, titleScene } from "limelight/parts";

start();

titleScene("limelight", "Limelight", "Presentations from a script.");
listScene("why-a-script", "Why a script", [
  "A script is text, thus an LLM can write it.",
  "One file gives a video and a live presentation.",
  "A change to the script shows in the preview immediately.",
]);
codeScene("a-scene-is-one-call", "A scene is one call", [
  "import { start, listScene } from \"limelight/parts\";",
  "",
  "start();",
  "listScene(\"why\", \"Why a script\", [\"A script is text.\"]);",
].join("\n"), { language: "js", note: "The library of parts adds a full scene with one call." });
imageScene("the-result", "The result", "assets/explainer-sheet.png", { note: "Each frame comes from the script." });
listScene("how-to-continue", "How to continue", [
  "Run limelight preview on the script.",
  "Change a scene, and look at the window.",
  "Run limelight render to make the MP4.",
]);
titleScene("thank-you", "Thank you");
