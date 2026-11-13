// A background that a shader draws. A shader is a small program that gives the color of each pixel.
// It moves with the time, and it continues to move while the playback waits at a mark.
presentation({ width: 1920, height: 1080, fps: 30, background: "#0b1020" });

// Three waves give a value from 0 to 1 at each pixel. The value mixes a dark color with a bright color.
// iValue is a number that the script changes: here it moves the bright color from blue to green.
const waves = `
uniform float2 iResolution;
uniform float iTime;
uniform float iValue;

half4 main(float2 position) {
  float2 uv = position / iResolution;
  float t = iTime * 0.4;
  float wave = sin(uv.x * 6.0 + t) + sin(uv.y * 4.0 - t * 1.3) + sin((uv.x + uv.y) * 5.0 + t * 0.7);
  float level = 0.5 + 0.5 * sin(wave);
  float3 dark = float3(0.04, 0.06, 0.13);
  float3 bright = mix(float3(0.25, 0.65, 0.84), float3(0.72, 0.94, 0.29), iValue);
  return half4(half3(mix(dark, bright, level * 0.55)), 1.0);
}`;

scene("shader", { title: "A shader" }, s => {
  s.note("The background continues to move while the presentation waits.");
  const back = s.shader(waves);
  const title = s.text("Shaders", { x: 960, y: 470, size: 220, bold: true, opacity: 0, shadow: { y: 8, blur: 30 } });
  const line = s.text("A small program gives the color of each pixel.", { x: 960, y: 650, size: 56, opacity: 0, shadow: { y: 4, blur: 20 } });

  s.wait(0.5);
  s.play(title.to({ opacity: 1 }, 0.8));
  s.play(line.to({ opacity: 1 }, 0.6));
  s.wait(2);
  s.waitForInput();

  // The script changes the value of the shader, and a panel shows a shader in a small rectangle.
  const panel = s.shader(waves, { x: 960, y: 880, width: 900, height: 160, radius: 40, opacity: 0, value: 1 });
  s.play(back.to({ value: 1 }, 2), panel.to({ opacity: 1 }, 1));
  s.wait(3);
  s.waitForInput();
});
