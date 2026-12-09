# Heimdall Scene Renderer — HB-16 Phase-2 spike

A MOMENTARY renderer: starts, renders ONE frame from a scene snapshot file,
writes one PNG, exits. No login, no session, no resident process.
This spike is a STEPPING STONE: it proves the rendering pipeline (real prim
meshing -> real texture decode/sample -> rasterization) that the end-state
design — one integrated hybrid viewer, a fork of the Heimdall Core stack
with the render module in-process — will host. See
~/workspace/your_files/tviheimr-realtime-av/VIEWER_RENDER_STUDY.md.

## Run

    export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH
    dotnet build -c Release
    bin/Release/net8.0/Heimdall.SceneRenderer fixture fixture/scene.json
    bin/Release/net8.0/Heimdall.SceneRenderer render fixture/scene.json proof/scene.png

## Snapshot format (v0)

    { "camera": { "position": [x,y,z], "target": [x,y,z], "fov_deg": 55,
                  "width": 640, "height": 480 },
      "prims": [ { "name": ..., "position": [x,y,z], "scale": [x,y,z],
                   "rotation": [x,y,z,w] (optional),
                   "profile_curve": "Square|Circle|IsoTriangle|EqualTriangle|RightTriangle|HalfCircle",
                   "path_curve": "Line",
                   "path_begin": 0, "path_end": 1, "profile_begin": 0, "profile_end": 1,
                   "path_taper_x": 0, "path_taper_y": 0, "path_twist": 0,
                   "path_twist_begin": 0, "path_shear_x": 0, "path_shear_y": 0,
                   "profile_hollow": 0,
                   "faces": { "default" | "<faceId>":
                     { "color": [r,g,b,a], "texture_file": "/abs/path.tga",
                       "repeat": [u,v], "offset": [u,v], "rotation": 0 } } } ] }

Prim specs are turned into real LibreMetaverse `Primitive` objects; meshing
consumes `Primitive.PrimData` and produces `OpenMetaverse.Rendering.FacetedMesh`
geometry — the same types the in-process design will use.

## Pieces

- `Mesher.cs` — HouseMesher: an original IRendering-surface implementation
  (the pinned 2.6.4 package ships the interface but no concrete mesher).
  Subset: Square/Circle/Triangle profiles on a Line path, HalfCircle revolve
  (sphere); taper/twist/shear applied. Not yet: cuts, hollow, Circle paths
  (torus), sculpts, LL mesh assets.
- `Rasterizer.cs` — CPU z-buffer rasterizer: view-space near-plane clipping,
  perspective-correct UV interpolation, per-face texture sampling, flat
  Lambert shading, sky-gradient background. Texture loaders: TGA, BMP, and
  JPEG2000 via HB-12's proven AssetTexture.Decode() road. PNG writer is the
  house dependency-free encoder (HB-12 pattern).
- `Program.cs` — CLI (render/fixture), Primitive construction, world transform.

## Proof (2026-12-08, purplelongship)

Fixture: ground plane + red box + blue cylinder + gold sphere + a crate
textured with a real Linden TGA from the pinned package's own assets.
proof/scene.png verified pixel-by-pixel at each object's projected position
(red (160,30,19), cylinder blue ratios 1:2:5.9, sphere gold ratios exact,
ground green (52,104,41) filling the lower frame, crate patch 59 distinct
colors = real texture sampling). One real bug found and fixed during proof:
triangles crossing the near plane were discarded whole (the ground vanished
below the horizon); view-space near-plane clipping fixed it.
Performance: 0.18 s wall cold start-to-PNG, 72 ms in-process, peak RSS
52,728 KB, process exits. 1,176 triangles, 640x480.

## vendor/ note

`vendor/libremetaverse/` is a read-only clone of upstream at the nuspec-pinned
commit, fetched for source STUDY. It is deliberately excluded from the build
(EnableDefaultCompileItems=false; only the three spike files compile) and no
code was taken from it into the spike.
