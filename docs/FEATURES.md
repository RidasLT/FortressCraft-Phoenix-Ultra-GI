# Features and settings

Open or close the menu with **NumPad /**. The white marker shows the game's own value, and the arrow resets one setting. Settings are saved. Controls the game cannot currently use are hidden.

## In stable 0.3.3 and all later versions

| Page | Settings |
|---|---|
| Reflections | Ground reflections, floor intensity, direct specular, screen space reflections, floor roughness filter |
| Lights | Specular level and highlight softness for spot and point lights, highlights in reflections |
| Colors | Saturation, contrast, temperature, tint, hue shift |
| Lighting | Exposure compensation, indirect diffuse, ambient occlusion, sun intensity, colour and shadows |
| Shadows | Sun softness, contact shadows |
| Atmosphere | Fog density, volumetric fog, fog colour, sky fog tint |
| Post Processing | Bloom, film grain, chromatic aberration, depth of field, tonemapping |

## Only in the experimental versions

### Global Illumination (from 0.3.4)

Light bounces from surfaces onto their surroundings. OFF by default. It works only in local single-player worlds.

| Setting | Range | Default |
|---|---|---|
| GI Intensity | 0–8× (above 1× is stronger than physically correct) | 1× |
| Trace Distance | 4–32 blocks | 32 |
| GI Quality | 8 / 12 / 24 / 48 / 64 / 128 rays | 8 |
| GI Resolution | 50 / 75 / 100 % | 50 % |
| GI Softness, GI Stability | 0–100 % | 50 % |

48 rays and more are experimental and expensive.

### Eye Adaptation (from 0.3.14)

The picture slowly gets brighter in dark places and returns to normal in the light. OFF by default.

| Setting | Range | Default |
|---|---|---|
| Adaptation Strength | 0–100 % | 50 % |
| Maximum Dark Boost | 0–4 EV | 2 EV |
| Light to Dark Time | 0.5–10 s | 3 s |
| Dark to Light Time | 0.1–5 s | 1 s |

### Natural Vision (0.3.17)

Eyes see less colour in the dark. OFF by default; needs Eye Adaptation.

| Setting | Range | Default |
|---|---|---|
| Dark Desaturation | 0–100 % | 40 % |
| Dark Color Shift | 0–100 % | 10 % |
| Light Recovery Glare | 0–100 % | 20 % |

### Share Settings (0.3.17)

Opens from the button at the bottom of the menu.

- **Export:** copies a code with all settings, only GI, or only Eye Adaptation and Natural Vision.
- **Import:** Paste, Validate, Preview, Apply. Undo Last Import brings the old settings back.
- A damaged or incompatible code is refused and nothing changes.
- The code contains only setting values. Nothing is sent over the internet.

### Live Tuning (from 0.3.14)

For testing only. OFF by default, never saved, and not included in shared codes. NumPad / stops it and restores the values.
