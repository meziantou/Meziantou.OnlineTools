namespace Meziantou.OnlineTools.Utils;

public sealed class WatermarkSettings
{
    public string Text { get; set; } = "CONFIDENTIAL";
    public string Color { get; set; } = "#808080";
    public int OpacityPercentage { get; set; } = 30;
    public WatermarkLayout Layout { get; set; } = WatermarkLayout.Center;

    /// <summary>Font size, in the unit of the document, or <see langword="null" /> to compute it from the document size.</summary>
    public double? FontSize { get; set; }

    /// <summary>Counterclockwise angle in degrees, or <see langword="null" /> to compute it from the layout.</summary>
    public double? Rotation { get; set; }

    /// <summary>Distance to the edges, in the unit of the document, or <see langword="null" /> for the default value.</summary>
    public double? Margin { get; set; }

    /// <summary>Space between the copies, in the unit of the document, or <see langword="null" /> for the default value.</summary>
    public double? TileSpacing { get; set; }

    public bool IsTiled => Layout is WatermarkLayout.Tiled;

    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(Text))
            return "The text is required.";

        if (OpacityPercentage is < 0 or > 100)
            return "The opacity must be between 0 and 100.";

        if (FontSize is <= 0 or > 65536)
            return "The font size must be a positive number up to 65536.";

        if (Margin is < 0)
            return "The margin must be a positive number.";

        if (TileSpacing is < 0)
            return "The spacing must be a positive number.";

        return null;
    }

    public (byte Red, byte Green, byte Blue) GetColor()
    {
        var rgb = Convert.FromHexString(Color.AsSpan(1));
        return (rgb[0], rgb[1], rgb[2]);
    }

    /// <summary>Converts the layout to the position enumeration of the library, whose members have the same names.</summary>
    public T GetPosition<T>()
        where T : struct, Enum
    {
        return IsTiled ? default : Enum.Parse<T>(Layout.ToString());
    }
}
