# Skeleton wave demo

A standalone page showing loading skeletons for Kendo-style grids, with one shared colour wave across every grid.

Open `index.html` in a browser. No build step and no dependencies.

- **One wave across all grids.** Each skeleton cell measures its position inside the grids area and offsets its gradient by it. A single CSS animation on the container drives every cell, so all grids stay in the same phase and speed.
- **Controls:** add or remove grids (up to 21), wave duration, wave angle.
- Follows the system light or dark theme, and stops animating when the system asks for reduced motion.
