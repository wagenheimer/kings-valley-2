#nullable enable
using System;

namespace KingsValley.Core.Common;

/// <summary>Chooses the size of the window the game opens with.</summary>
public static class WindowSizing
{
    /// <summary>The largest share of the screen the starting window may take on each axis.</summary>
    public const float MaxScreenFraction = 0.8f;

    /// <summary>
    /// The default window (<see cref="GameConstants.DefaultWindowWidth"/> x <see cref="GameConstants.DefaultWindowHeight"/>),
    /// shrunk when needed so it fits in <see cref="MaxScreenFraction"/> of a <paramref name="screenWidth"/> x
    /// <paramref name="screenHeight"/> screen. A notebook screen is often smaller than the 4x window.
    /// </summary>
    /// <remarks>
    /// The window keeps the design aspect ratio. It prefers a whole multiple of the 256x212 design size, so the
    /// pixel art stays even; on a screen too small even for 1x it scales below 1x. An unknown screen
    /// size (zero or negative) keeps the default.
    /// </remarks>
    public static (int Width, int Height) InitialSize(int screenWidth, int screenHeight)
    {
        int width = GameConstants.DefaultWindowWidth;
        int height = GameConstants.DefaultWindowHeight;
        if (screenWidth <= 0 || screenHeight <= 0)
            return (width, height);

        float maxWidth = screenWidth * MaxScreenFraction;
        float maxHeight = screenHeight * MaxScreenFraction;
        if (width <= maxWidth && height <= maxHeight)
            return (width, height);

        float fit = Math.Min(maxWidth / GameConstants.DesignWidth, maxHeight / GameConstants.DesignHeight);
        float scale = fit >= 1f ? MathF.Floor(fit) : fit;
        return (Math.Max(1, (int)(GameConstants.DesignWidth * scale)),
                Math.Max(1, (int)(GameConstants.DesignHeight * scale)));
    }
}
