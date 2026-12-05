# Volumetric Clouds for URP (third party)

From https://github.com/jiaozi158/UnityVolumetricCloudsURP (commit 26c59bd, 2025-05-17), MIT licence (LICENSE.txt),
by jiaozi158, ported from HDRP's volumetric clouds. Only its `Assets/VolumetricClouds` folder is copied here.

Our changes:
- `VolumetricCloudsVolume.cs`: `bottomAltitude` may go below 0 (was min 0.01), so a cloud sea can lie under the
  world origin (Mrs Magic's summit is at y ~0, the clouds below it). The shader works in planet space, so a negative
  altitude just puts the layer below y 0.
- `VolumetricCloudsURP.cs`: the longest ray-march step is altitudeRange / 24 (was / 8): our clouds pass tens of
  meters from the camera, and 14 m steps smeared them. The ray then reaches ~1 km (steps x 256), beyond which the
  sky painting's own cloud sea shows.
- `VolumetricCloudsURP.cs`: `VolumetricCloudsURP.TimeOverride` (static, -1 = off): when set, the wind, vertical
  shape and vertical erosion offsets are computed from that time instead of summed frame by frame from game time,
  so a moment of a take always renders the same clouds. TakeReplay sets it to the clip time. In that mode the
  vertical erosion offset follows `verticalErosionWindSpeed` (the package's running sum uses
  `erosionSpeedMultiplier`, a slip from the HDRP port).

Used only on the PC renderer (`Assets/Settings/PC_Renderer.asset`), i.e. for Render Take's virtual clips; the Quest's
Mobile renderer doesn't have the feature, so a scene's Volumetric Clouds override does nothing there.
Credit for the video description: "Volumetric clouds: jiaozi158/UnityVolumetricCloudsURP (MIT)".
