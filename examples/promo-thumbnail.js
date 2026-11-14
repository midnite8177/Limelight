// The thumbnail of the video about Limelight, as one frame of 1280 by 720.
//   limelight frame examples/promo-thumbnail.js --at 0 -o examples/promo-thumbnail.png
presentation({ width: 1280, height: 720, fps: 30, background: "#060a14" });

const lime = "#b7f04a", blue = "#3fa7d6";

// A bright area behind the code, and dark corners.
const glow = `
uniform float2 iResolution;

half4 main(float2 position) {
  float2 uv = position / iResolution;
  float lightRight = smoothstep(0.75, 0.0, distance(uv, float2(0.78, 0.45)));
  float lightLeft = smoothstep(0.6, 0.0, distance(uv, float2(0.05, 1.0)));
  float3 color = float3(0.02, 0.04, 0.09) + float3(0.10, 0.36, 0.52) * lightRight + float3(0.30, 0.42, 0.08) * lightLeft;
  return half4(half3(color), 1.0);
}`;

scene("thumbnail", s => {
  s.shader(glow);

  // The code, on a panel that is not level.
  const panel = s.group({ x: 985, y: 345, rotation: -5 });
  panel.rect({ width: 530, height: 400, radius: 28, gradient: ["#1c2a48", "#0d1424"], stroke: lime, strokeWidth: 5, shadow: { y: 26, blur: 70, color: "#000000", opacity: 0.7 } });
  ["#ff5f57", "#febc2e", "#28c840"].forEach((fill, i) => panel.ellipse({ x: -228 + i * 30, y: -165, width: 18, height: 18, fill }));
  panel.code('scene("hook", s => {\n  s.say("This video\n    is a script.");\n  s.play(title.to(\n    { scale: 1 }, 0.7));\n});', { x: -232, y: 25, size: 33, lineHeight: 1.5, fill: "#d6deeb" });

  // The words, with a dark shadow that keeps them clear on the bright area.
  const shadow = { y: 6, blur: 24, color: "#000000", opacity: 0.8 };
  s.text("THIS VIDEO", { x: 56, y: 170, size: 106, bold: true, align: "left", fill: "#ffffff", shadow });
  s.text("IS A SCRIPT", { x: 56, y: 290, size: 106, bold: true, align: "left", gradient: [lime, "#e6ff8a"], gradientAngle: 0, shadow });

  s.row({ x: 56, y: 430, anchor: "left", padding: 20, background: { fill: lime, radius: 16 } },
    row => row.text("no editor. one file.", { size: 44, bold: true, fill: "#0a0f1c" }));
  s.text("Limelight", { x: 56, y: 620, size: 96, bold: true, align: "left", fill: lime, shadow });
  s.wait(1);
});
