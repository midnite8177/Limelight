// A cube that turns, with a video on each face.
// Each face plays a different one-second part of one video file in a loop.
presentation({ width: 1280, height: 720, fps: 30, background: "#00000a", perspective: 1400 });

scene("cube", s => {
  s.video("assets/space.mp4", { x: 640, y: 360, width: 1280, loop: true, ambient: true, opacity: 0.5 });
  s.audio("assets/tune.m4a", { loop: true, volume: 0.4, fadeIn: 1 });

  // A group holds the six faces. The faces turn with the group, and the group draws the far faces first.
  const size = 320, half = size / 2;
  const cube = s.group({ x: 640, y: 360, rotationX: -22, rotationY: 30, scale: 0 });
  const faces = [
    { z: half },                        // front
    { z: -half, rotationY: 180 },       // back
    { x: half, rotationY: 90 },         // right
    { x: -half, rotationY: -90 },       // left
    { y: -half, rotationX: 90 },        // top
    { y: half, rotationX: -90 },        // bottom
  ];
  faces.forEach((face, i) => {
    cube.video("assets/clip.mp4", {
      ...face, width: size, height: size,
      start: i * 0.5, end: i * 0.5 + 1, loop: true, ambient: true,
    });
  });

  s.caption("A cube with a video on each face.");
  s.play(cube.to({ scale: 1 }, 0.8, "easeOutCubic"));

  // One full turn is a loop with no seam, thus the cube turns until the presenter presses Space.
  s.loopUntilInput(() => {
    s.play(cube.to({ rotationY: 390 }, 6, "linear"));
    s.play(cube.to({ rotationY: 30 }, 0));
  });

  s.caption("");
  s.play(cube.to({ scale: 0, rotationX: 60 }, 0.6));
});
