# Stellar Evolution — Codebase Architecture

> **Living Document**: Update this file whenever adding a new cosmic scale level, scene, shader, or subsystem. Leave `[PLANNED]` entries updated as modules move from planned to implemented.

---

## 1. Project Overview & Multi-Scale Hierarchy

**Stellar Evolution** is a deterministic, multi-scale procedural universe simulator built with **Godot 4.8 (C# / .NET)** and **Jolt Physics**. Every cosmic object — from galaxy clusters down to individual volumetric galaxy structures — is deterministically synthesized from a 64-bit identity seed and a centralized `GenerationContext` resource.

### Engine & Runtime Configuration

- **Engine**: Godot 4.8 (`C#`, `Mobile` feature tag in [`project.godot`](../project.godot); volumetric fog uses `256 × 256 × 256` froxels with `use_filter=0`)
- **Physics**: Jolt Physics (`3d/physics_engine="Jolt Physics"`)
- **Window / Stretch**: `mode=2`, `window/stretch/mode="canvas_items"`, `window/stretch/aspect="expand"`
- **Main Scene**: [`src/UI/control.tscn`](../src/UI/control.tscn) (`uid://bbfsfr7300r5x`)
- **Unit Scale (Cluster Level)**: `1` world length unit = `100 Mpc` (defined in [`src/UI/Utils/AstronomicalUnits.cs`](../src/UI/Utils/AstronomicalUnits.cs))

### Cosmic Scale Hierarchy

```mermaid
flowchart TD
    S0["Scale 0: Cosmic Web & Galaxy Clusters (1 u = 100 Mpc) — IMPLEMENTED"]
    S1["Scale 1: Cluster Member Galaxies (NFW + Schechter) — IMPLEMENTED"]
    S2["Scale 2: 128x128x128 Volumetric Galaxy View — IMPLEMENTED"]
    S3["Scale 3: Star Clusters & Giant Molecular Clouds — PLANNED"]
    S4["Scale 4: Stellar & Planetary Systems — PLANNED"]
    S5["Scale 5: Individual Stars & Stellar Evolution — PLANNED"]

    S0 -->|"Click / zoom < 300 Mpc"| S1
    S1 -->|"Enter on selected galaxy (full scene swap)"| S2
    S2 -->|"Future: select region / cluster"| S3
    S3 -->|"Future: select system"| S4
    S4 -->|"Future: inspect star"| S5
```

---

## 2. Scene Graph & State Lifecycle

The application currently swaps between two standalone scenes, fully unloading the previous scene and preserving all state/parameters in [`src/UniverseMap/UniverseMapState.cs`](../src/UniverseMap/UniverseMapState.cs):

### Cluster / Galaxy Map Scene ([`src/UI/control.tscn`](../src/UI/control.tscn))

- `SubViewportContainer` (root UI container, `focus_mode = 2`)
  - `UniverseMap` (`SubViewport`)
    - `WorldEnvironment` (volumetric fog enabled, `length = 32.0`)
      - `Camera3D` ([`src/UniverseMap/OrbitCamera.cs`](../src/UniverseMap/OrbitCamera.cs))
      - `GalaxyClusterChunkManager` ([`src/UniverseMap/GalaxyClusterMultiMesh/GalaxyClusterChunkManager.cs`](../src/UniverseMap/GalaxyClusterMultiMesh/GalaxyClusterChunkManager.cs))
      - `GalaxyDotFieldManager` ([`src/UniverseMap/GalaxyClusterMultiMesh/GalaxyDotFieldManager.cs`](../src/UniverseMap/GalaxyClusterMultiMesh/GalaxyDotFieldManager.cs))
  - `OverlayUI` (`CanvasLayer`, layer `10`)
    - `ClusterInfoPanel` ([`src/UI/ClusterInfoPanel.cs`](../src/UI/ClusterInfoPanel.cs))

### Standalone Galaxy View Scene ([`src/GalaxyView/galaxy_view.tscn`](../src/GalaxyView/galaxy_view.tscn))

- `GalaxyView` (`Node3D`, [`src/GalaxyView/GalaxyViewController.cs`](../src/GalaxyView/GalaxyViewController.cs))
  - Dynamically builds `WorldEnvironment` (ACES Filmic tonemapping, dynamic `VolumetricFogLength`, controlled HDR glow with `GlowBloom = 0.0`)
  - `GalaxyFogVolume` (`FogVolume` with `RenderingServer.FogVolumeShape.Box`, sized proportionally to the fitted 3D physical galaxy dimensions and rotated to its local triaxial `Orientation`)
  - `GalaxyOrbitCamera` (`Camera3D`, orbit + exponential scroll/pinch zoom)
  - `GalaxyHudLayer` (`CanvasLayer`, layer `10`, styled via `ExponentialTheme` & `MathLabel`)

### Scene-Swap & Persistence Flow

1. Selecting a galaxy and pressing `Enter` creates an immutable `GalaxySceneSnapshot` (via `GalaxySceneSnapshot.FromGalaxy(...)` in [`src/UniverseMap/UniverseMapState.cs`](../src/UniverseMap/UniverseMapState.cs)) capturing the galaxy, its `GalaxyStructureParameters`, its mother cluster summary, and a cloned `GenerationContext`.
2. Camera transform, yaw, pitch, and selection metadata are saved to `UniverseMapState`, and the scene switches to `res://src/GalaxyView/galaxy_view.tscn`.
3. Pressing `ESC`, `Backspace`, or clicking `← CLUSTER MAP` returns to `res://src/UI/control.tscn`, restoring the saved camera state and `GenerationContext`.

---

## 3. Complete Module & File Inventory

### Universe Map Core (`src/UniverseMap/`)

| File | Responsibility | Status |
| --- | --- | --- |
| [`src/UniverseMap/GenerationContext.cs`](../src/UniverseMap/GenerationContext.cs) | `[GlobalClass] Resource` centralizing all cosmology, GPU cluster distribution, cluster astrophysics, galaxy population, and streaming limits. Supports Inspector editing, `.tres` presets, and `Clone()`. | Implemented |
| [`src/UniverseMap/UniverseMapState.cs`](../src/UniverseMap/UniverseMapState.cs) | Static cross-scene state store and `GalaxySceneSnapshot` immutable record preserving camera state, active selection, and `GenerationContext` across full scene swaps. | Implemented |
| [`src/UniverseMap/OrbitCamera.cs`](../src/UniverseMap/OrbitCamera.cs) | Smooth orbit/WASD camera with focus-target orientation, slow focused movement, exponential target zoom (enabled at cluster level, disabled without a target or when a galaxy is selected), and session restore. | Implemented |

### Galaxy Cluster & Member Galaxy Streaming (`src/UniverseMap/GalaxyClusterMultiMesh/`)

| File | Responsibility | Status |
| --- | --- | --- |
| [`src/UniverseMap/GalaxyClusterMultiMesh/GalaxyClusterChunkManager.cs`](../src/UniverseMap/GalaxyClusterMultiMesh/GalaxyClusterChunkManager.cs) | Manages concentric chunk streaming (`RenderDistance`, `LoadDistance = RenderDistance + 1` invisible preload shell, `DespawnDistance` hysteresis), drains up to `MaxChunkFinalizesPerFrame` completed worker chunks per frame, handles cluster ray/screen picking, and supports `ApplyContext`. | Implemented |
| [`src/UniverseMap/GalaxyClusterMultiMesh/GalaxyClusterChunkFactory.cs`](../src/UniverseMap/GalaxyClusterMultiMesh/GalaxyClusterChunkFactory.cs) | Owns the local `RenderingDevice` for `res://src/shaders/compute_clusters.glsl` on a dedicated background thread (`GalaxyClusterGpuWorker`), dispatching priority-ordered async chunk computes with zero main-thread `Sync()` stalls. | Implemented |
| [`src/UniverseMap/GalaxyClusterMultiMesh/GalaxyClusterChunk.cs`](../src/UniverseMap/GalaxyClusterMultiMesh/GalaxyClusterChunk.cs) | Holds a chunk's `GalaxyCluster` list and `MultiMeshInstance3D` proxy spheres (supporting both precomputed async lists and factory sync fallback); cross-fades clusters to hidden when internal galaxies become visible. | Implemented |
| [`src/UniverseMap/GalaxyClusterMultiMesh/GalaxyCluster.cs`](../src/UniverseMap/GalaxyClusterMultiMesh/GalaxyCluster.cs) | `RefCounted` data model and lazy astrophysical solver producing `GalaxyClusterProperties` (mass, virial radius, age, redshift, metallicity, baryon fractions, $\sigma_v$, $T_X$, $L_X$, richness, dynamical state). | Implemented |
| [`src/UniverseMap/GalaxyClusterMultiMesh/Galaxy.cs`](../src/UniverseMap/GalaxyClusterMultiMesh/Galaxy.cs) | `RefCounted` member galaxy model, cluster population generator (`GenerateForCluster`), `GalaxyStructureParameters` 3D decomposition, and shared `internal static EstimateColorFromAge(...)` color helper. | Implemented |
| [`src/UniverseMap/GalaxyClusterMultiMesh/GalaxyDotFieldManager.cs`](../src/UniverseMap/GalaxyClusterMultiMesh/GalaxyDotFieldManager.cs) | Deterministically populates internal galaxies for the closest visible clusters (rank & frustum hysteresis), renders 3D physical-size delegate spheres (`2 * EffectiveRadiusKpc`), handles galaxy selection, and triggers the swap to Galaxy View on `Enter`. | Implemented |
| [`src/UniverseMap/GalaxyClusterMultiMesh/GalaxyIconOverlay.cs`](../src/UniverseMap/GalaxyClusterMultiMesh/GalaxyIconOverlay.cs) | 2D `CanvasLayer` rendering a procedural `320 × 64` 5-morphology icon atlas (`BCG`, `E`, `S0`, `S`, `Irr`), hover/selected reticles, and `ExponentialTheme` name tags projected from the `SubViewport`. | Implemented |

### Galaxy View (`src/GalaxyView/`)

| File | Responsibility | Status |
| --- | --- | --- |
| [`src/GalaxyView/galaxy_view.tscn`](../src/GalaxyView/galaxy_view.tscn) | Minimal root scene hosting `GalaxyViewController`. | Implemented |
| [`src/GalaxyView/GalaxyViewController.cs`](../src/GalaxyView/GalaxyViewController.cs) | Builds the `WorldEnvironment` (ACES tonemapping, dynamic `VolumetricFogLength`), proportional rotated `FogVolume`, orbit/zoom camera, and `ExponentialTheme` + `MathLabel` HUD, streaming `128³ → 256³ → 512³` from `StartProgressiveRefinement(...)` with amortized `ImageTexture3D` slice uploads. | Implemented |
| [`src/GalaxyView/GalaxyVolumeGenerator.cs`](../src/GalaxyView/GalaxyVolumeGenerator.cs) | Thread-local GPU compute baker with parallel `128³` CPU fallback and low-priority background `ProgressiveVolumeSession` (`128³` two-pass base + Z-slabbed `256³` & `512³` direct-pack refinement sharing identical bounds and exposure normalization). | Implemented |
| [`src/GalaxyView/StellarEvolutionModel.cs`](../src/GalaxyView/StellarEvolutionModel.cs) | Dust-temp/metallicity-modulated Kroupa IMF, Tout et al. (1996) ZAMS fits, Hurley et al. (2000) SSE lifetimes/states, Cummings et al. (2018) WD IFMR, Mestel/Nauenberg WDs, Fryer et al. (2012) NS/BH remnants, and MK spectral classification. | Implemented |
| [`src/GalaxyView/HrEvolutionTracks.cs`](../src/GalaxyView/HrEvolutionTracks.cs) | Published Equivalent Evolutionary Point (EEP) H-R track database (**MIST v1.2 Choi+16 / Dotter+16**, **Miller Bertolami+16**, **Laughlin+97**, **Burrows+01**) with `log M` Catmull–Rom interpolation and **Pols+98** metallicity shifts. | Implemented |
| [`src/GalaxyView/GalacticIsmModel.cs`](../src/GalaxyView/GalacticIsmModel.cs) | Deterministic catalog of real physical nebulae (emission, dark molecular, reflection, planetary, supernova remnants), two-process chemical enrichment (`[Fe/H]`, `[α/Fe]`), ISRF `U`, and equilibrium dust temperature `T_dust`. | Implemented |
| [`src/GalaxyView/GalaxyStarChunkManager.cs`](../src/GalaxyView/GalaxyStarChunkManager.cs) | Proximity-triggered on-the-fly background chunk streaming of evolved stars (`MultiMesh` glowing spheres), central SMBH placement/picking, and physical nebulae (`galaxy_nebula.gdshader`, hidden via `ShowNebulae = false`) with fixed per-galaxy parsec chunk size and 1:1 mass conservation. | Implemented |
| [`src/GalaxyView/SupermassiveBlackHole.cs`](../src/GalaxyView/SupermassiveBlackHole.cs) | Scientific central SMBH/IMBH/UMBH solver: Kormendy & Ho (2013) / Reines & Volonteri (2015) mass, Kerr spin & ISCO, radiative efficiency, Eddington ratio, Shakura–Sunyaev disk temperature, Blandford–Znajek jets, and sphere of influence. | Implemented |

### UI & Utilities (`src/UI/` and `src/UI/Utils/`)

| File | Responsibility | Status |
| --- | --- | --- |
| [`src/UI/control.tscn`](../src/UI/control.tscn) | Main application scene combining the 3D `UniverseMap` `SubViewport` and `ClusterInfoPanel` overlay. | Implemented |
| [`src/UI/ClusterInfoPanel.cs`](../src/UI/ClusterInfoPanel.cs) | Draggable Exponential Idle-styled inspection panel displaying distance, hero signature, and scientific parameters for the selected cluster or galaxy. | Implemented |
| [`src/UI/Utils/ExponentialTheme.cs`](../src/UI/Utils/ExponentialTheme.cs) | Centralized palette, Computer Modern / LaTeX serif font loader, spacing tokens, `StyleBoxFlat` builders, and widget factories (`CreateLabel`, `CreateMathLabel`, `AddKeyValueRow`, `CreateMinimizeButton`, `CreateCloseButton`, `CreateSidebarTabButton`, `CreateHairlineSeparator`). | Implemented |
| [`src/UI/Utils/UiSidebar.cs`](../src/UI/Utils/UiSidebar.cs) | Reusable top-right collapsible sidebar holding minimized panel tabs with one-click restore and `Restore All` support across Cluster Map and Galaxy View. | Implemented |
| [`src/UI/Utils/StarDiagramsControl.cs`](../src/UI/Utils/StarDiagramsControl.cs) | Custom vector diagram control rendering elemental composition bars, concentric interior cutaways, live H-R diagrams (with ZAMS + evolutionary track), and Kerr black hole spacetime geometry. | Implemented |
| [`src/UI/Utils/MathLabel.cs`](../src/UI/Utils/MathLabel.cs) | Custom `Control` parsing `_x` / `_{...}` subscripts, `^x` / `^{...}` superscripts, and `\_` / `\^` escapes into scaled, baseline-shifted Computer Modern runs. | Implemented |
| [`src/UI/Utils/AstronomicalUnits.cs`](../src/UI/Utils/AstronomicalUnits.cs) | Double-precision IAU/SI constants, `LengthUnit` converters, cluster-unit helpers (`1 u = 100 Mpc`), plain-text formatters, and math-markup formatters (`FormatScientificMath`, `FormatSolarMassMath`, `FormatTemperatureKeVMath`). | Implemented |
| [`src/UI/Utils/CelestialNameGenerator.cs`](../src/UI/Utils/CelestialNameGenerator.cs) | Deterministic Greco-Latin & classical Arabic astronomical name generator with phonotactic filtering and gender-matched qualifiers. | Implemented |
| [`src/UI/Utils/DeterministicHash.cs`](../src/UI/Utils/DeterministicHash.cs) | Cross-platform deterministic 64-bit SplitMix64 mixing and FNV-1a string hashing (replaces `System.HashCode`). | Implemented |

### Shaders (`src/shaders/`)

| File | Type | Responsibility | Status |
| --- | --- | --- | --- |
| [`src/shaders/compute_clusters.glsl`](../src/shaders/compute_clusters.glsl) | Compute (GLSL 450) | Generates chunk cluster positions, radii, elongations, and filament-aligned orientations using domain-warped 3D Worley `F1/F3` & `F1/F4` noise. | Implemented |
| [`src/shaders/compute_filament.glsl`](../src/shaders/compute_filament.glsl) | Compute (GLSL 450) | Standalone 3D filament density field image generator (`rgba16f` `image3D`). | Implemented |
| [`src/shaders/compute_galaxy_volume_eval.glsl`](../src/shaders/compute_galaxy_volume_eval.glsl) | Compute (GLSL 450) | Pass 1 GPU galaxy volume baker: evaluates Sérsic, Freeman/sech², Lin–Shu spiral, Ferrers bar, triaxial irregular, ridged turbulence, ragged knots, population gradients, Cardelli–Clayton–Mathis reddening, and shared-memory peak reduction. | Implemented |
| [`src/shaders/compute_galaxy_volume_pack.glsl`](../src/shaders/compute_galaxy_volume_pack.glsl) | Compute (GLSL 450) | Pass 2 GPU packer: normalizes emission against Pass 1 peak, applies gamma-2.2 encoding + fixed-scale dust optical depth, and packs RGBA8 via `packUnorm4x8`. | Implemented |
| [`src/shaders/compute_galaxy_volume_slab.glsl`](../src/shaders/compute_galaxy_volume_slab.glsl) | Compute (GLSL 450) | Single-pass Z-slabbed direct-pack baker for progressive `256³` / `512³` background refinement (reuses `128³` exposure normalization; keeps GPU buffers at `4 MB` / `16 MB`). | Implemented |
| [`src/shaders/galaxy_cluster.gdshader`](../src/shaders/galaxy_cluster.gdshader) | Spatial | Unshaded soft radial-falloff transparent sphere shader for galaxy clusters (`discard` when `COLOR.a <= 0.001`). | Implemented |
| [`src/shaders/galaxy_dot.gdshader`](../src/shaders/galaxy_dot.gdshader) | Spatial | Unshaded opaque facing-glow shader for 3D galaxy delegate spheres. | Implemented |
| [`src/shaders/galaxy_volume.gdshader`](../src/shaders/galaxy_volume.gdshader) | Fog | Samples `128³–512³` `ImageTexture3D`; decodes gamma-2.2 optically-thin stellar emission (RGB) and physical dust optical depth (A) with resolution-aware sub-texel sharpening, smooth edge fade, and outer space-gas halo attenuation. | Implemented |
| [`src/shaders/galaxy_star.gdshader`](../src/shaders/galaxy_star.gdshader) | Spatial | Additive glowing-sphere shader for streamed `MultiMesh` stars with per-state profiles (MS/protostar, giant corona, compact WD/NS pinprick, BH rim). | Implemented |
| [`src/shaders/galaxy_nebula.gdshader`](../src/shaders/galaxy_nebula.gdshader) | Spatial | Translucent procedural 3D noise shader rendering emission nebulae, dark molecular nebulae, reflection nebulae, planetary nebula shells, and SNR shock shells. | Implemented |
| [`src/shaders/galaxy_smbh.gdshader`](../src/shaders/galaxy_smbh.gdshader) | Spatial | Ray-marched/analytic central SMBH shader with pitch-black shadow core, lensed photon ring, Keplerian Doppler-beamed accretion disk, gravitational lensing arches, and optional Blandford–Znajek jets. | Implemented |

---

## 4. Core Subsystems Deep-Dive

### 4.1 Async GPU Compute Chunk Streaming

- `GalaxyClusterChunkManager` streams concentric cubic shells around the camera: chunks within `RenderDistance` (`ChunkSpawnDistance`, default `5`) are `Visible = true` and pickable; chunks in the `+1` outer shell up to `LoadDistance = RenderDistance + 1` (default `6`) are pre-computed asynchronously off-thread with `Visible = false`; chunks beyond `DespawnDistance` (default `7`, always `>= LoadDistance`) are despawned.
- `GalaxyClusterChunkFactory` prepares `compute_clusters.glsl` on the main thread and hands exclusive ownership of its `RenderingDevice` and RIDs to the dedicated `GalaxyClusterGpuWorker` background thread, which prioritizes the closest pending chunk, executes `Submit()`/`Sync()`/`BufferGetData()`, and pushes pure-C# `CompletedChunkData` results onto a `ConcurrentQueue`.
- The main thread finalizes up to `MaxChunkFinalizesPerFrame` (default `8`) completed chunks per frame, materializing `GalaxyCluster` objects and `MultiMesh` instances with zero main-thread GPU sync stall.
- Each cluster's deterministic identity `Seed = DeterministicHash.Combine(Chunk, Location)` guarantees reproducible names, astrophysics, and galaxy populations independent of visit order or platform.

### 4.2 Galaxy Proxy Rendering & Selection

- `GalaxyDotFieldManager` maintains an independent `MultiMesh` of real physical-size 3D sphere delegates (`2 * EffectiveRadiusKpc`) for up to `MaxPopulatedClusters = 96` closest visible clusters, using rank and frustum hysteresis to prevent pop-in flickering.
- `GalaxyIconOverlay` projects crisp 2D morphology icons (`BCG`, `E`, `S0`, `S`, `Irr`) over 3D delegates so distant galaxies remain legible at `100–300 Mpc`.
- Clusters cross-fade from richness-matched translucent alpha down to `0.0` (hidden & discarded) as internal galaxies populate inside them.

### 4.3 Tight Anisotropic Volumetric Galaxy Pipeline

`GalaxyVolumeGenerator.Generate(...)` runs in three stages:

1. **Stage A — Per-axis physical search envelope `[sMin, sMax]`**: Tailored to each morphology (`Irregular (Irr)` includes the secondary lobe and clump knots; disk galaxies use `truncR`, `z0`, bulge, and bar bounds; ellipticals/BCGs use triaxial `bulgeRe` bounds).
2. **Stage B — Fast `32³` parallel coarse scan (`computeColor: false`)**: Computes the bounding box of cells with density `>= 0.012 * coarseMaxDen`, padded by 1 coarse cell + 8% margin and a `6%` minimum aspect floor. Symmetric morphologies stay centered at `(0, 0, 0)`; `Irregular (Irr)` keeps asymmetric tight bounds in its local triaxial frame (with `Orientation` applied to the `FogVolume` node).
3. **Pass 1 & Pass 2 — `128³` anisotropic bake (`computeColor: true`)**: Evaluates independent per-axis steps `(stepX, stepY, stepZ)` with a 1-voxel zero border shell, 4-octave `Fbm3` + `RidgedFbm3` turbulence, local stellar-population color gradients, ragged clump knots, and Cardelli–Clayton–Mathis RGB dust reddening. RGB encodes gamma-2.2 optically-thin emission; A encodes gamma-2.2 pure dust optical depth on a fixed physical scale (`rawDust / 1.8`).

`GalaxyViewController` renders the volume inside a proportionally scaled `FogVolume` with ACES Filmic tonemapping (`TonemapWhite = 6.0f`, `GlowBloom = 0.0f`, `GlowHdrThreshold = 1.15f`) and dynamically updates `VolumetricFogLength = Math.Clamp(_distance + _volumeBoundingRadius * 1.25f, 12.0f, 95.0f)` so the `256` depth froxels remain concentrated inside the galaxy.

### 4.4 UI Styling & Math Typography Contract

- **Zero hardcoded colors/fonts in UI code**: All panels, separators, buttons, fonts, and spacing tokens come from [`src/UI/Utils/ExponentialTheme.cs`](../src/UI/Utils/ExponentialTheme.cs).
- **True subscripts & superscripts**: `MathLabel` parses `_x`, `_{...}`, `^x`, `^{...}` (with `\_` / `\^` escapes). Multi-character scripts **must** be braced (e.g., `N_{gal}`, `R_{200}`, `R_{e,b}`, `10^{10}`).

---

## 5. Future Additions — Planned Modules & Extension Templates

### Planned Modules Registry

| Planned Module / File | Target Scale | Purpose | Status |
| --- | --- | --- | --- |
| `src/UniverseMap/Presets/*.tres` | All | Serialized `GenerationContext` presets (e.g., standard $\Lambda$CDM, dwarf-rich, high-metallicity, filamentary). | `[PLANNED]` |
| [`src/shaders/compute_galaxy_volume_eval.glsl`](../src/shaders/compute_galaxy_volume_eval.glsl) & [`compute_galaxy_volume_pack.glsl`](../src/shaders/compute_galaxy_volume_pack.glsl) | Scale 2 | Two-pass GLSL 450 compute pipeline for `GalaxyVolumeGenerator` (`RenderingDevice`, with automatic parallel CPU fallback). | Implemented |
| `StarClusterView/` | Scale 3 | Open/globular star clusters and giant molecular clouds (Plummer/King profiles, Jeans fragmentation, H II ionization bubbles). | `[PLANNED]` |
| `SystemView/` | Scale 4 | Single/binary/multiple stellar systems, protoplanetary disks, Keplerian orbits, and exoplanet architectures. | `[PLANNED]` |
| `StellarEvolution/` | Scale 5 | Single-star evolutionary tracks (main sequence → RGB/AGB → WD/NS/BH), HR diagram view, and nucleosynthetic yields. | `[PLANNED]` |
| `SaveSystem/` | Cross-scale | Bookmarking/serialization of `GenerationContext`, camera coordinates, and discovered object IDs. | `[PLANNED]` |

### Checklist for Adding a New Cosmic Scale Level

1. Add any shared generation parameters to [`src/UniverseMap/GenerationContext.cs`](../src/UniverseMap/GenerationContext.cs) (and update `Clone()` + safe getters).
2. Derive deterministic seeds solely via [`src/UI/Utils/DeterministicHash.cs`](../src/UI/Utils/DeterministicHash.cs) from the parent object's `Seed` + index/cell coordinates.
3. Add an immutable snapshot record to [`src/UniverseMap/UniverseMapState.cs`](../src/UniverseMap/UniverseMapState.cs) to preserve parameters across full scene swaps.
4. Keep all UI colors, fonts, and spacing in [`src/UI/Utils/ExponentialTheme.cs`](../src/UI/Utils/ExponentialTheme.cs) and render formulas with `MathLabel` (bracing multi-char subscripts/superscripts).
5. Document new files in **Section 3** of this document and new papers/formulas in [`docs/ASTROPHYSICS_AND_FORMULAS.md`](ASTROPHYSICS_AND_FORMULAS.md).

### New Module Entry Template

Copy and fill in when adding a new module:

```markdown
| [`Path/To/NewFile.cs`](../Path/To/NewFile.cs) | Brief responsibility summary (inputs, outputs, key parameters). | Implemented / WIP |
```
