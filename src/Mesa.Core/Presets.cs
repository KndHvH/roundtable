namespace Mesa.Core;
public static class Presets
{
    public static readonly (string Name, float[] Gains)[] All =
        [("Neutral", [0, 0, 0, 0, 0]), ("Footsteps", [-6, -3, 1, 6, 3]), ("Clear voice", [-4, -1, 3, 4, 0]), ("Full bass", [7, 3, 0, 0, 1]), ("Late night", [-7, -2, 2, 1, -3])];
}
