
# Darker Weather Nights

Darker Weather Nights is a Synthesis patcher for Skyrim SE/AE/VR that darkens night-time weather by scaling every relevant color field and night fog distance values. It reproduces the behavior of [Darker Weather Nights - xEdit Script](https://www.nexusmods.com/skyrimspecialedition/mods/164521).

## Problem it solves

Typically, “darker nights” mods uniformly reduce Image Space brightness, which makes not only the environment, but also light sources unnaturally dim. Some also lower Image Space sunlight scale, which controls moonlit lighting and does not apply to grass - creating a risk of visibly bright grass at night.

## How it works

Configurable multipliers scale the night-time RGB values and fog distances (FNAM) in WTHR (Weather) records.
They also scale the RGB values in the VOLI (Volumetric Lighting) records referenced by the night slot of HNAM.

- PNAM - Cloud Colors (night): darker overcast/cloud layers.
- NAM0 - Weather Colors (night): sky upper/lower, horizon ring, ambient, sunlight (moonlight), fog near/far, effect lighting, sky statics, water brightness, moon glare.
- DALC - Directional Ambient Lighting Colors (night): lateral fill (sides), downward sky ambient (Z‑), upward ground bounce (Z+), ambient specular.
- HNAM - Volumetric Lighting (night reference colors).
- FNAM - Fog Distance (night).

It does not touch day/dawn/dusk values, image spaces, interior lighting, or non‑weather/volumetric lighting records.

## Settings

`DarkerWeatherNightsSettings.cs` exposes every multiplier via the Synthesis UI.

Weather Overrides let you set separate multipliers for individual weathers.

## Compatibility

- Compatible with most weather mods; tested with Azurite Weathers and Obsidian Weathers.
- Default settings change only vanilla weather records, avoiding custom weathers from mods like Lux.
