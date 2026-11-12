// Makes assets/space.mp4: a flight through stars that has no visible seam when it plays in a loop.
// On each ray from the center, the stars are at the radii first * growth^n. In one period, each star
// moves to the radius of the next star, thus the last frame is equal to the first frame.
presentation({ width: 1280, height: 720, fps: 30, background: "#00000a" });

const period = 3, steps = 6, rays = 70, starsPerRay = 6, growth = 2.2;
let seed = 7;
const random = () => (seed = (seed * 16807) % 2147483647) / 2147483647;

scene("flight", s => {
  const stars = [];
  for (let ray = 0; ray < rays; ray++) {
    const angle = random() * Math.PI * 2;
    const first = 8 * Math.pow(growth, random());
    const fill = ["#ffffff", "#cfe0ff", "#ffe9c4"][ray % 3];
    for (let n = 0; n < starsPerRay; n++) {
      // The value of a star at the phase u, where u goes from 0 to 1 in one period.
      const at = u => {
        const radius = first * Math.pow(growth, n + u);
        return {
          x: 640 + Math.cos(angle) * radius,
          y: 360 + Math.sin(angle) * radius,
          scale: 0.12 + radius / 260,
          opacity: Math.min(1, (n + u) / 1.5),
        };
      };
      stars.push({ node: s.ellipse({ width: 6, height: 6, fill, ...at(0) }), at });
    }
  }
  for (let step = 1; step <= steps; step++)
    s.play(...stars.map(star => star.node.to(star.at(step / steps), period / steps, "linear")));
});
