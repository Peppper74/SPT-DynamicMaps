using System;
using System.Globalization;
using BepInEx.Configuration;
using UnityEngine;

namespace DynamicMaps.Config;

/// <summary>
/// BepInEx 6 refuses <see cref="Color"/> out of the box: <c>Bind&lt;Color&gt;</c> throws
/// "Type UnityEngine.Color is not supported by the config system" and the whole plugin fails to load
/// (seen on BepInXDX 6.0.0-be.59). Registering a converter makes the existing "r,g,b,a" values in
/// com.mpstark.dynamicmaps.cfg keep working without touching any marker colour.
/// </summary>
public static class ColorConverter
{
    public static void RegisterConfigConverter()
    {
        try
        {
            TomlTypeConverter.AddConverter(typeof(Color), new TypeConverter
            {
                ConvertToString = (value, _) =>
                {
                    var color = (Color)value;
                    return string.Join(",",
                        color.r.ToString("0.####", CultureInfo.InvariantCulture),
                        color.g.ToString("0.####", CultureInfo.InvariantCulture),
                        color.b.ToString("0.####", CultureInfo.InvariantCulture),
                        color.a.ToString("0.####", CultureInfo.InvariantCulture));
                },
                ConvertToObject = (value, _) =>
                {
                    var parts = value.Split(',');
                    if (parts.Length < 3)
                    {
                        throw new FormatException($"'{value}' is not an rgba color");
                    }

                    float r = float.Parse(parts[0], CultureInfo.InvariantCulture);
                    float g = float.Parse(parts[1], CultureInfo.InvariantCulture);
                    float b = float.Parse(parts[2], CultureInfo.InvariantCulture);
                    float a = parts.Length > 3 ? float.Parse(parts[3], CultureInfo.InvariantCulture) : 1f;

                    return new Color(r, g, b, a);
                }
            });
        }
        catch (ArgumentException)
        {
            // Already registered (another plugin or a previous config load) - the existing one is fine.
        }
    }
}
