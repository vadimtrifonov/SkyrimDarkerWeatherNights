using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Cache;
using Mutagen.Bethesda.Plugins.Order;
using Mutagen.Bethesda.Skyrim;
using Mutagen.Bethesda.Synthesis;

namespace DarkerWeatherNights;

internal sealed class WeatherProcessor
{
    private readonly IPatcherState<ISkyrimMod, ISkyrimModGetter> _state;
    private readonly DarkerWeatherNightsSettings _settings;
    private readonly Dictionary<FormKey, DarkerWeatherNightsSettings.WeatherOverride> _overrides;
    private readonly Dictionary<(FormKey Source, double Multiplier), FormKey> _nightVolumetricLights = new();
    private static readonly HashSet<ModKey> VanillaWeatherModKeys = new()
    {
        ModKey.FromNameAndExtension("Skyrim.esm"),
        ModKey.FromNameAndExtension("Dawnguard.esm"),
        ModKey.FromNameAndExtension("Dragonborn.esm"),
    };

    private int _colorChanges;
    private int _fogDistanceChanges;
    private int _weatherChanges;
    private int _overriddenWeathers;

    public WeatherProcessor(
        IPatcherState<ISkyrimMod, ISkyrimModGetter> state,
        DarkerWeatherNightsSettings settings)
    {
        _state = state;
        _settings = settings;
        _overrides = settings.OverridesByWeather();
    }

    public void Run()
    {
        var missingOverrides = new HashSet<FormKey>(_overrides.Keys);

        foreach (var weatherGetter in _state.LoadOrder.PriorityOrder.Weather().WinningOverrides())
        {
            INightMultipliers multipliers = _settings;
            if (_overrides.TryGetValue(weatherGetter.FormKey, out var weatherOverride))
            {
                // Listing a weather is an explicit choice, so it bypasses the default selection.
                multipliers = weatherOverride;
                missingOverrides.Remove(weatherGetter.FormKey);
            }
            else if (!IsSelectedByDefault(weatherGetter))
            {
                continue;
            }

            if (WouldDiscardVolumetricLinks(weatherGetter))
            {
                continue;
            }

            if (weatherOverride != null)
            {
                _overriddenWeathers++;
            }

            Weather? patchWeather = null;
            Weather EnsurePatchWeather() => patchWeather ??= _state.PatchMod.Weathers.GetOrAddAsOverride(weatherGetter);

            var weatherRecordChanged = false;
            weatherRecordChanged |= ScaleCloudLayers(weatherGetter, multipliers, EnsurePatchWeather);
            weatherRecordChanged |= ScaleNam0WeatherColors(weatherGetter, multipliers, EnsurePatchWeather);
            weatherRecordChanged |= ScaleDirectionalAmbientLighting(weatherGetter, multipliers, EnsurePatchWeather);
            weatherRecordChanged |= ScaleFogDistances(weatherGetter, multipliers, EnsurePatchWeather);
            weatherRecordChanged |= ScaleVolumetricLighting(weatherGetter, multipliers, EnsurePatchWeather);

            if (weatherRecordChanged)
            {
                _weatherChanges++;
            }
        }

        Console.WriteLine(
            $"Darker Weather Nights: Weather records changed: {_weatherChanges}. Color fields adjusted: {_colorChanges}. Fog distance fields adjusted: {_fogDistanceChanges}. Weathers using an override: {_overriddenWeathers}.");

        foreach (var weather in missingOverrides)
        {
            Console.WriteLine($"Darker Weather Nights: Warning: Override weather {weather} is not in the load order.");
        }
    }

    private bool IsSelectedByDefault(IWeatherGetter weather)
    {
        var editorId = weather.EditorID;
        if (!string.IsNullOrEmpty(editorId))
        {
            if (string.Equals(editorId, "WorldMapWeather", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (editorId.StartsWith("FX", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return _settings.WeatherInclusion != DarkerWeatherNightsSettings.WeatherInclusionMode.Vanilla ||
               VanillaWeatherModKeys.Contains(weather.FormKey.ModKey);
    }

    private static bool WouldDiscardVolumetricLinks(IWeatherGetter weather)
    {
        // Synthesis can substitute an older Mutagen version than the project specifies.
        if (weather.FormVersion < 43 && weather.VolumetricLighting != null &&
            typeof(Weather).Assembly.GetName().Version < new Version(0, 55, 0))
        {
            Console.WriteLine(
                $"Darker Weather Nights: Warning: Skipping {weather.EditorID} ({weather.FormKey}, form version {weather.FormVersion}). " +
                "Mutagen would discard its volumetric lighting links (HNAM). Use Mutagen 0.55.0 or newer in Synthesis.");
            return true;
        }

        return false;
    }

    private bool ScaleCloudLayers(IWeatherGetter source, INightMultipliers multipliers, Func<Weather> ensureDestination)
    {
        var srcClouds = source.Clouds;
        var changed = false;

        for (var i = 0; i < srcClouds.Count; i++)
        {
            var srcLayer = srcClouds[i];
            if (srcLayer?.Colors == null)
            {
                continue;
            }

            var index = i;
            changed |= ScaleWeatherColorNight(
                srcLayer.Colors,
                () =>
                {
                    var dstClouds = ensureDestination().Clouds;
                    if (index >= dstClouds.Length)
                    {
                        return null;
                    }

                    return dstClouds[index]?.Colors;
                },
                multipliers.PNAM.NightMultiplier);
        }

        return changed;
    }

    private bool ScaleNam0WeatherColors(IWeatherGetter source, INightMultipliers multipliers, Func<Weather> ensureDestination)
    {
        var changed = false;

        changed |= ScaleWeatherColorNight(
            source.SkyUpperColor,
            () => ensureDestination().SkyUpperColor,
            multipliers.NAM0.SkyUpperNightMultiplier);
        changed |= ScaleWeatherColorNight(
            source.FogNearColor,
            () => ensureDestination().FogNearColor,
            multipliers.NAM0.FogNearNightMultiplier);
        changed |= ScaleWeatherColorNight(
            source.AmbientColor,
            () => ensureDestination().AmbientColor,
            multipliers.NAM0.AmbientNightMultiplier);
        changed |= ScaleWeatherColorNight(
            source.SunlightColor,
            () => ensureDestination().SunlightColor,
            multipliers.NAM0.SunlightNightMultiplier);
        changed |= ScaleWeatherColorNight(
            source.SkyLowerColor,
            () => ensureDestination().SkyLowerColor,
            multipliers.NAM0.SkyLowerNightMultiplier);
        changed |= ScaleWeatherColorNight(
            source.HorizonColor,
            () => ensureDestination().HorizonColor,
            multipliers.NAM0.HorizonNightMultiplier);
        changed |= ScaleWeatherColorNight(
            source.EffectLightingColor,
            () => ensureDestination().EffectLightingColor,
            multipliers.NAM0.EffectLightingNightMultiplier);
        changed |= ScaleWeatherColorNight(
            source.FogFarColor,
            () => ensureDestination().FogFarColor,
            multipliers.NAM0.FogFarNightMultiplier);
        changed |= ScaleWeatherColorNight(
            source.SkyStaticsColor,
            () => ensureDestination().SkyStaticsColor,
            multipliers.NAM0.SkyStaticsNightMultiplier);
        changed |= ScaleWeatherColorNight(
            source.WaterMultiplierColor,
            () => ensureDestination().WaterMultiplierColor,
            multipliers.NAM0.WaterMultiplierNightMultiplier);
        changed |= ScaleWeatherColorNight(
            source.MoonGlareColor,
            () => ensureDestination().MoonGlareColor,
            multipliers.NAM0.MoonGlareNightMultiplier);

        return changed;
    }

    private bool ScaleDirectionalAmbientLighting(IWeatherGetter source, INightMultipliers multipliers, Func<Weather> ensureDestination)
    {
        var srcColors = source.DirectionalAmbientLightingColors;
        var srcNight = srcColors?.Night;
        if (srcNight == null)
        {
            return false;
        }

        var changed = false;
        changed |= ScaleColorByFactor(
            srcNight.DirectionalXPlus,
            multipliers.DALC.SidesNightMultiplier,
            color =>
            {
                var dstNight = ensureDestination().DirectionalAmbientLightingColors?.Night;
                if (dstNight == null)
                {
                    return false;
                }

                dstNight.DirectionalXPlus = color;
                return true;
            });
        changed |= ScaleColorByFactor(
            srcNight.DirectionalXMinus,
            multipliers.DALC.SidesNightMultiplier,
            color =>
            {
                var dstNight = ensureDestination().DirectionalAmbientLightingColors?.Night;
                if (dstNight == null)
                {
                    return false;
                }

                dstNight.DirectionalXMinus = color;
                return true;
            });
        changed |= ScaleColorByFactor(
            srcNight.DirectionalYPlus,
            multipliers.DALC.SidesNightMultiplier,
            color =>
            {
                var dstNight = ensureDestination().DirectionalAmbientLightingColors?.Night;
                if (dstNight == null)
                {
                    return false;
                }

                dstNight.DirectionalYPlus = color;
                return true;
            });
        changed |= ScaleColorByFactor(
            srcNight.DirectionalYMinus,
            multipliers.DALC.SidesNightMultiplier,
            color =>
            {
                var dstNight = ensureDestination().DirectionalAmbientLightingColors?.Night;
                if (dstNight == null)
                {
                    return false;
                }

                dstNight.DirectionalYMinus = color;
                return true;
            });
        changed |= ScaleColorByFactor(
            srcNight.DirectionalZMinus,
            multipliers.DALC.ZNegativeNightMultiplier,
            color =>
            {
                var dstNight = ensureDestination().DirectionalAmbientLightingColors?.Night;
                if (dstNight == null)
                {
                    return false;
                }

                dstNight.DirectionalZMinus = color;
                return true;
            });
        changed |= ScaleColorByFactor(
            srcNight.DirectionalZPlus,
            multipliers.DALC.ZPositiveNightMultiplier,
            color =>
            {
                var dstNight = ensureDestination().DirectionalAmbientLightingColors?.Night;
                if (dstNight == null)
                {
                    return false;
                }

                dstNight.DirectionalZPlus = color;
                return true;
            });
        changed |= ScaleColorByFactor(
            srcNight.Specular,
            multipliers.DALC.SpecularNightMultiplier,
            color =>
            {
                var dstNight = ensureDestination().DirectionalAmbientLightingColors?.Night;
                if (dstNight == null)
                {
                    return false;
                }

                dstNight.Specular = color;
                return true;
            });

        return changed;
    }

    private bool ScaleVolumetricLighting(IWeatherGetter source, INightMultipliers multipliers, Func<Weather> ensureDestination)
    {
        var nightLink = source.VolumetricLighting?.Night;
        var multiplier = multipliers.HNAM.VolumetricLightingNightMultiplier;
        if (nightLink == null || multiplier == 1)
        {
            return false;
        }

        if (!_nightVolumetricLights.TryGetValue((nightLink.FormKey, multiplier), out var nightKey))
        {
            var baseline = nightLink.TryResolve(_state.LinkCache);
            if (baseline == null ||
                !TryGetVolumetricColorChannels(baseline, out var r, out var g, out var b) ||
                IsAchromatic(r, g, b))
            {
                return false;
            }

            var scaledR = ScaleVolumetricChannel(r, multiplier);
            var scaledG = ScaleVolumetricChannel(g, multiplier);
            var scaledB = ScaleVolumetricChannel(b, multiplier);
            if (scaledR == r && scaledG == g && scaledB == b)
            {
                return false;
            }

            // Source EditorIDs can be missing or repeated. Key persistent allocations by source FormKey,
            // and by multiplier where an override scales the same light differently.
            var allocation = multiplier == _settings.HNAM.VolumetricLightingNightMultiplier
                ? $"DWN_Night_{baseline.FormKey}"
                : $"DWN_Night_{baseline.FormKey}_{multiplier.ToString("R", CultureInfo.InvariantCulture)}";
            nightKey = _state.PatchMod.GetNextFormKey(allocation);
            var night = _state.PatchMod.VolumetricLightings.DuplicateInAsNewRecord(baseline, nightKey);
            night.EditorID = $"DWN_{baseline.EditorID ?? "VOLI"}_{nightKey.ID:X6}";
            night.ColorR = scaledR;
            night.ColorG = scaledG;
            night.ColorB = scaledB;

            _nightVolumetricLights.Add((nightLink.FormKey, multiplier), nightKey);
            _colorChanges++;
        }

        ensureDestination().VolumetricLighting!.Night.SetTo(nightKey);
        return true;
    }

    private bool ScaleFogDistances(IWeatherGetter source, INightMultipliers multipliers, Func<Weather> ensureDestination)
    {
        var near = source.FogDistanceNightNear;
        var far = source.FogDistanceNightFar;
        var scaledNear = (float)(near * multipliers.FNAM.FogDistanceNightNearMultiplier);
        var scaledFar = (float)(far * multipliers.FNAM.FogDistanceNightFarMultiplier);
        var nearChanged = scaledNear != near;
        var farChanged = scaledFar != far;
        if (!nearChanged && !farChanged)
        {
            return false;
        }

        if (!float.IsFinite(scaledNear) || !float.IsFinite(scaledFar) ||
            (near < far && scaledNear >= scaledFar))
        {
            Console.WriteLine(
                $"Darker Weather Nights: Warning: Keeping original night fog distances for {source.EditorID} ({source.FormKey}). " +
                $"Scaling near/far from {near}/{far} to {scaledNear}/{scaledFar} would produce an invalid range.");
            return false;
        }

        var destination = ensureDestination();
        destination.FogDistanceNightNear = scaledNear;
        destination.FogDistanceNightFar = scaledFar;
        _fogDistanceChanges += nearChanged && farChanged ? 2 : 1;
        return true;
    }

    private bool ScaleWeatherColorNight(
        IWeatherColorGetter? source,
        Func<WeatherColor?> getDestination,
        double multiplier)
    {
        if (source == null)
        {
            return false;
        }

        return ScaleColorByFactor(
            source.Night,
            multiplier,
            color =>
            {
                var destination = getDestination();
                if (destination == null)
                {
                    return false;
                }

                destination.Night = color;
                return true;
            });
    }

    private bool ScaleColorByFactor(Color baseline, double multiplier, Func<Color, bool> apply)
    {
        if (!HasColorData(baseline))
        {
            return false;
        }

        var scaled = ScaleColor(baseline, multiplier);
        if (ColorsEqual(scaled, baseline))
        {
            return false;
        }

        if (!apply(scaled))
        {
            return false;
        }

        _colorChanges++;
        return true;
    }

    private static Color ScaleColor(Color baseline, double multiplier)
    {
        var r = ScaleChannel(baseline.R, multiplier);
        var g = ScaleChannel(baseline.G, multiplier);
        var b = ScaleChannel(baseline.B, multiplier);
        return Color.FromArgb(baseline.A, r, g, b);
    }

    private static byte ScaleChannel(byte value, double multiplier)
    {
        var scaled = value * multiplier;
        return ClampByte(scaled);
    }

    private static byte ClampByte(double value)
    {
        return (byte)Math.Clamp((int)Math.Round(value, MidpointRounding.AwayFromZero), 0, 255);
    }

    private static bool HasColorData(Color color)
    {
        if (color.IsEmpty)
        {
            return false;
        }

        var isBlack = color.R == 0 && color.G == 0 && color.B == 0;
        var isWhite = color.R == 255 && color.G == 255 && color.B == 255;
        return !(isBlack || isWhite);
    }

    private static bool ColorsEqual(Color left, Color right)
    {
        return left.ToArgb() == right.ToArgb();
    }

    private static bool TryGetVolumetricColorChannels(
        IVolumetricLightingGetter source,
        out float r,
        out float g,
        out float b)
    {
        if (!source.ColorR.HasValue || !source.ColorG.HasValue || !source.ColorB.HasValue)
        {
            r = g = b = 0f;
            return false;
        }

        r = source.ColorR.Value;
        g = source.ColorG.Value;
        b = source.ColorB.Value;
        return true;
    }

    private static bool IsAchromatic(float r, float g, float b)
    {
        return (IsApproximately(r, 0f) && IsApproximately(g, 0f) && IsApproximately(b, 0f)) ||
               (IsApproximately(r, 1f) && IsApproximately(g, 1f) && IsApproximately(b, 1f));
    }

    private static bool IsApproximately(float value, float target)
    {
        return Math.Abs(value - target) <= 0.01f;
    }

    private static float ScaleVolumetricChannel(float value, double multiplier)
    {
        var scaled = value * multiplier;
        return (float)Math.Clamp(scaled, 0f, 255f);
    }
}
