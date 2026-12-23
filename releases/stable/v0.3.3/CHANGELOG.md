# Advanced Graphics Control Center 0.3.3 · stable · first public release

Mod ID `InferSSD.PhoenixReflections`. Promoted 2026-12-23 by copying `releases/testing/v0.3.3` byte for byte (not rebuilt).

## Features in this release

- Lighting page: exposure compensation, indirect diffuse, ambient occlusion, sun intensity, sun color and sun shadows.
- Ground reflections: floor probes, floor intensity, direct specular, screen space reflections, floor roughness filter.
- Spot Lights: spotlight specular level and highlight softness. Point Lights: point specular and softness.
- Colors: saturation, contrast, temperature, tint, hue shift and color filter, shadows, midtones and highlights.
- Atmosphere: fog density, volumetric fog, fog color and sky fog tint.
- Post Processing: bloom, film grain, chromatic aberration, depth of field, tonemapping, vignette, motion blur and lens distortion.
- Original game value marker on each slider, a reset for each parameter, Restore Game Defaults and saved preferences.
- NumPad / opens and closes the panel.

## 0.3.3 change (from testing)

- Spot Lights: the original Spot record gets the 0.2.2 eligibility and minRoughness adjustment before Spot Specular Level is applied. Residual positive Spot specularDimmer values are suppressed on the private player copy while Spotlight Specular is OFF.
