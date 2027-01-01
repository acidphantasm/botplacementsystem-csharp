using BotPlacementSystemServer.Models;

namespace BotPlacementSystemServer.Web.Core;

public record GroundMapLayer(string Image, string Credit, string License, double MinX, double MinZ, double MaxX, double MaxZ, int Rotation, double ImageAspectRatio, double ViewportScale = 0.94, string Deck = "Ground Floor")
{
    public bool HasFloors => MapFloorBounds.ByGroundImage.ContainsKey(Image);

    public GroundMapLayer ForPoints(IEnumerable<BossZoneMarker> points)
    {
        var bounds = MapFloorBounds.ByGroundImage[Image];
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var point in points)
        {
            var containingFloor = bounds.Where(bound => bound.Contains(point)).MinBy(bound => bound.Volume);
            var image = containingFloor?.Image ?? Image;
            counts[image] = counts.GetValueOrDefault(image) + 1;
        }

        var selectedImage = Image;
        var largestCount = counts.GetValueOrDefault(Image);
        foreach (var (image, count) in counts)
        {
            if (count <= largestCount && (count != largestCount || selectedImage == Image || string.CompareOrdinal(image, selectedImage) >= 0))
            {
                continue;
            }
            
            selectedImage = image;
            largestCount = count;
        }
        
        if (selectedImage == Image)
        {
            return this;
        }

        var selected = bounds.First(bound => bound.Image == selectedImage);
        return this with
        {
            Image = selected.Image,
            Deck = selected.Name
        };
    }

    public static GroundMapLayer? ForMap(string map)
    {
        return map switch
        {
            "bigmap" => new GroundMapLayer("Customs-Ground_Level.svg", "Shebuka / Tarkov.dev, modified by acidphantasm", "Shebuka-LICENSE.txt", -372, -306, 698, 235, 180, 1062.48 / 535.17),
            "end_of_line" => new GroundMapLayer("EndOfLine-Ground.svg", "acidphantasm", "acidphantasm-LICENSE.txt", -208.5, -193.25, 222.75, 257.25, 0, 1725.0 / 1802, Deck: "Ground Level"),
            "factory4_day" or "factory4_night" or "factory_event" => new GroundMapLayer("Factory-Ground_Floor.svg", "Shebuka / Tarkov.dev, modified by dirtbikercj", "Shebuka-LICENSE.txt", -65, -64.5, 77.6, 67.2, 90, 130.82 / 141.23, 0.8),
            "sandbox" or "sandbox_high" => new GroundMapLayer("GroundZero-Ground_Level.svg", "Shebuka / Tarkov.dev", "Shebuka-LICENSE.txt", -99, -124, 249, 364, 90, 488.45 / 348.93),
            "interchange" => new GroundMapLayer("Interchange-Ground_Level.svg", "Shebuka / Tarkov.dev, modified by acidphantasm", "Shebuka-LICENSE.txt", -477.51, -446.57, 610.59, 438.49, 180, 1190.14 / 965.65),
            "laboratory" or "laboratory_dark" or "laboratory_event" => new GroundMapLayer("Labs_First_Level.svg", "Shebuka / Tarkov.dev", "Shebuka-LICENSE.txt", -292, -441, -96, -223, 270, 720.0 / 586),
            "labyrinth" => new GroundMapLayer("Labyrinth.svg", "acidphantasm", "acidphantasm-LICENSE.txt", -52.5, -36.5, 50.7, 75.3, 90, 940.38 / 860.89),
            "lighthouse" => new GroundMapLayer("Lighthouse.svg", "Shebuka", "Shebuka-LICENSE.txt", -545, -998, 512, 721, 90, 1722.95 / 1059.38),
            "rezervbase" => new GroundMapLayer("Reserve-Ground_Level.svg", "Shebuka", "Shebuka-LICENSE.txt", -303.5, -275, 292, 271.5, 180, 827.29 / 761.16),
            "shoreline" => new GroundMapLayer("Shoreline-Ground_Level.svg", "Shebuka", "Shebuka-LICENSE.txt", -1060, -415, 508, 622, 180, 1559.57 / 1032.49),
            "tarkovstreets" => new GroundMapLayer("StreetsOfTarkov-Ground_Level.svg", "Shebuka", "Shebuka-LICENSE.txt", -279, -299, 324, 533, 90, 831.58 / 605.32),
            "icebreaker" => new GroundMapLayer("Icebreaker-Deck_1.svg", "acidphantasm", "acidphantasm-LICENSE.txt", -17.68, -99.65, 17.68, 86.66, 90, 2100.0 / 416, Deck: "Infirmary"),
            "terminal" => new GroundMapLayer("Terminal.svg", "Shebuka / Tarkov.dev", "Shebuka-LICENSE.txt", -433, -580, 463, 475, 180, 887.70096 / 1043.9554),
            "woods" => new GroundMapLayer("Woods-Ground_Level.svg", "Shebuka, modified by acidphantasm", "Shebuka-LICENSE.txt", -756, -915, 647, 443, 180, 1470.3 / 1420.6),
            _ => null
        };
    }

    public (double Left, double Top) Project(double x, double z)
    {
        var horizontal = (x - MinX) / (MaxX - MinX);
        var vertical = (z - MinZ) / (MaxZ - MinZ);

        var (left, top) = Rotation switch
        {
            0 => (100 * horizontal, 100 * (1 - vertical)),
            90 => (100 * (1 - vertical), 100 * (1 - horizontal)),
            180 => (100 * (1 - horizontal), 100 * vertical),
            270 => (100 * vertical, 100 * horizontal),
            _ => throw new InvalidOperationException($"Unsupported map rotation {Rotation}.")
        };
        return (50 + (left - 50) * ViewportScale, 50 + (top - 50) * ViewportScale);
    }
}
