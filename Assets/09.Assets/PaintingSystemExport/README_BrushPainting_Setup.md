# Brush Painting Setup

Copy the contents of this folder into the target Unity project's `Assets` folder.

## 1. Scene Objects

Create one empty GameObject:

- Name: `PaintManager`
- Add component: `PaintManager`
- Assign:
  - `Texture Paint` -> `TNTC/TexturePainter`
  - `Extend Islands` -> `TNTC/ExtendIslands`
  - `Brush Texture` -> optional brush alpha PNG. If empty, a default soft noisy brush is generated.

Create another empty GameObject:

- Name: `BrushPainter`
- Add component: `BrushPainter`
- Assign:
  - `Cam` -> your main camera
  - `Paint Color` -> desired paint color
  - `Brush Size` -> start with `0.05`
  - `Spacing` -> start with `0.01`
  - `Strength` -> start with `0.6`

## 2. Paintable Wall/Floor

For every object that should receive paint:

- Add a Collider. `MeshCollider` is recommended for accurate `RaycastHit.textureCoord`.
- Add component: `Paintable`
- Assign a material that reads `_MaskTexture`, such as `PaintableWall`.
- Make sure the mesh has usable UVs.

## 3. Test

Enter Play Mode, hold left mouse button, and drag across the paintable object.

The brush painter uses the hit UV coordinate and stamps a brush texture repeatedly between the previous and current mouse positions. This creates a continuous painted stroke instead of a paint-ball splat.

## 4. Tuning

- `Brush Size`: bigger value makes a wider stroke.
- `Spacing`: smaller value makes strokes smoother but costs more performance.
- `Strength`: higher value makes paint more opaque.
- `Brush Texture`: use a grayscale/alpha PNG for custom texture. White/opaque areas paint strongly; transparent areas do not paint.

## 5. Common Problems

- Nothing paints: check that there is one active `PaintManager` in the scene.
- Paint appears on the wrong material: make sure the painted object uses a material with `_MaskTexture`.
- Brush does not follow the surface: use a `MeshCollider` and check the mesh UVs.
- Shader fields are missing: make sure the project uses URP/Shader Graph support if using `Paintable.shadergraph`.
