# Beyond the Walls Phase II development credits

Project design, direction, manual scene revisions, and individual course submission by Qasim Zaka. OpenAI Codex provided implementation, documentation, and testing assistance. The High Concept, Expanded Game Design and Level Blueprint, Phase I design draft, and subsequent review records were used as design references.

| Project code | Purpose and development assistance |
| --- | --- |
| `Assets/BTW/Scripts/BTWPlayerController.cs`, `BTWInteractor.cs`, `BTWObjectiveState.cs` | Player input, shoulder camera and stance, contextual interaction, and objective sequence. Codex assisted with camera, motion, progression, and browser input revisions. |
| `Assets/BTW/Scripts/BTWGuardPatrol.cs` and the level-specific navigation and objective components | Patrol navigation, detection, pursuit, search, and scripted level state. Codex assisted with AI behavior, validation routes, and editor tooling. |
| `Assets/BTW/R4/BTWCampaign*.cs`, `BTWPreferences.cs` | Campaign screens, chapter checkpoint, scoring, restart, and settings. Codex assisted with game integration and menus using Unity APIs. |
| `Assets/BTW/R4/BTWFieldKit.cs`, `BTWFieldPlacement.cs`, `BTWThrownStone.cs` | Field pickups, aiming, projectile, and distraction. Codex assisted with the field systems and regression tests. |
| `Assets/BTW/R4/BTWWebChapters.cs`, `Assets/BTW/R4/Editor`, `Assets/WebGLTemplates` | Chapter bundles, headers and pointer handling documented in the hosting handoff. Codex assisted with release tooling, WebGL integration, and validation. |

## Asset references

- Poly Haven materials, props, and HDRIs are credited with author and source per asset in `Assets/BTW/Documentation/AssetSources.txt`. The source lists them under CC0. [Poly Haven license](https://polyhaven.com/license)
- Low Poly Humanoids and Universal Animation Library by Quaternius are credited with their CC0 notices in `Assets/BTW/Level01/OccupiedVillage/Production02/Characters/Character Sources.md` and the accompanying license files. [Quaternius Universal Animation Library](https://quaternius.com/packs/universalanimationlibrary.html)
- The active surface footstep bank derives from CC0 recordings. Authors, links, edits, and paths are in `Assets/BTW/R4/Audio/R4.1 Footstep Credits.txt`.
- The `Rock_01` source is from Low-Poly Simple Nature Pack by JustCreate. The store lists the standard Unity Asset Store EULA. [Asset Store listing](https://assetstore-fallback.unity.com/packages/3d/environments/landscapes/low-poly-simple-nature-pack-162153)
- Unity Technologies' Terrain HDRP Demo Scene is retained for terrain and vegetation dependencies. Its included `ThirdPartyNotices.txt` identifies the package terms and individual notices.
- The forest and outpost terrain use `BladePhoto` and `DryBladePhoto`, adapted from the `Foliage01` texture atlas in **Ultra Realistic Grass Foliage** by Environmentalist on CGTrader. The public listing displays Royalty Free License (no AI). The adaptation converts the atlas maps to Unity material textures and creates a dry color variation. CGTrader's terms distinguish incorporated game content from distribution of reusable asset files. Editable source handoff remains subject to the applicable acquisition terms or separate permission. [CGTrader listing](https://www.cgtrader.com/free-3d-models/plant/grass/ultra-realistic-grass-foliage) · [CGTrader terms](https://www.cgtrader.com/pages/terms-and-conditions)
- The source foliage refinement pack includes adaptations of Some Foliage by soidev. The publisher page lists CC Attribution and a NoAI tag. Other downloaded source inputs and technical adaptations are described in `Assets/BeyondTheWalls/Art/FoliageVehicleRefinement_20261015/Documentation/Production_Summary.md`. [Some Foliage source and terms](https://sketchfab.com/3d-models/some-foliage-5e806681504a4642a16a59c057d34e8d)

Unity components and package code are attributed by `Packages/manifest.json`, `Packages/packages-lock.json`, and the resolved packages' own license and notice files. The Phase II editor/test utilities and scene assets are retained for reproducibility.
