using BotPlacementSystemServer.Models;

namespace BotPlacementSystemServer.Web.Core;

internal record MapFloorBounds(string Image, string Name, double MinX, double MinZ, double MinHeight, double MaxX, double MaxZ, double MaxHeight)
{
    public double Volume
    {
        get => (MaxX - MinX) * (MaxZ - MinZ) * (MaxHeight - MinHeight);
    }

    public bool Contains(BossZoneMarker point)
    {
        return point.X > MinX && point.X < MaxX && point.Z > MinZ && point.Z < MaxZ && point.Y > MinHeight && point.Y < MaxHeight;
    }

    public static readonly Dictionary<string, MapFloorBounds[]> ByGroundImage = new()
    {
        ["Customs-Ground_Level.svg"] =
        [
            new MapFloorBounds("Customs-Underground_Level.svg", "Underground", 98, -78, -100, 127, -30, 0.5),
            new MapFloorBounds("Customs-Underground_Level.svg", "Underground", 239, -41, -100, 270, 4, 0.5),
            new MapFloorBounds("Customs-Underground_Level.svg", "Underground", 620, -137, -100, 635, -125, 0.5),
            new MapFloorBounds("Customs-Underground_Level.svg", "Underground", 458, -122, -100, 473, -110, 0.5),
            new MapFloorBounds("Customs-Underground_Level.svg", "Underground", 308, -184, -100, 314, -173, 0.5),
            new MapFloorBounds("Customs-Underground_Level.svg", "Underground", 323, -88, -100, 349, -32, 0.5),
            new MapFloorBounds("Customs-Underground_Level.svg", "Underground", 193, -158, -100, 219, -137, 0.5),
            new MapFloorBounds("Customs-Ground_Level.svg", "Ground Floor", -372, -306, -100, 698, 235, 100),
            new MapFloorBounds("Customs-Second_Floor.svg", "2nd Floor", 406, -98, 2.7, 422, -83, 100),
            new MapFloorBounds("Customs-Second_Floor.svg", "2nd Floor", 80, -82, 2.7, 130, -27, 6.5),
            new MapFloorBounds("Customs-Second_Floor.svg", "2nd Floor", 17, -100, 2.7, 77, -28, 7.5),
            new MapFloorBounds("Customs-Second_Floor.svg", "2nd Floor", 240, -85, 2.7, 300, 4, 7.5),
            new MapFloorBounds("Customs-Second_Floor.svg", "2nd Floor", 165, 125, 2.7, 243, 190, 5.0),
            new MapFloorBounds("Customs-Second_Floor.svg", "2nd Floor", 72, -170, 2.7, 116, -83, 6.5),
            new MapFloorBounds("Customs-Second_Floor.svg", "2nd Floor", 341, -84, 2.7, 356, -30, 6.5),
            new MapFloorBounds("Customs-Second_Floor.svg", "2nd Floor", 321, -59, 2.7, 334, -52, 6.5),
            new MapFloorBounds("Customs-Second_Floor.svg", "2nd Floor", 577, -1, 2.7, 589, 10, 6.5),
            new MapFloorBounds("Customs-Second_Floor.svg", "2nd Floor", 532, -134, 2.7, 580, -104, 100),
            new MapFloorBounds("Customs-Second_Floor.svg", "2nd Floor", 599, -139, 2.7, 625, -120, 100),
            new MapFloorBounds("Customs-Second_Floor.svg", "2nd Floor", -223, -131, 5.7, -199, -90, 100),
            new MapFloorBounds("Customs-Second_Floor.svg", "2nd Floor", 169, -160, 5.7, 239, 3, 100),
            new MapFloorBounds("Customs-Second_Floor.svg", "2nd Floor", 316, -95, 5.7, 336, -56, 100),
            new MapFloorBounds("Customs-Second_Floor.svg", "2nd Floor", 556, -92, 5.7, 584, -46, 100),
            new MapFloorBounds("Customs-Second_Floor.svg", "2nd Floor", 65, -22, 5.7, 93, 0, 100),
            new MapFloorBounds("Customs-Second_Floor.svg", "2nd Floor", 450, -90, 14, 497, -44, 15),
            new MapFloorBounds("Customs-Third_Floor.svg", "3rd Floor", 80, -82, 6.5, 130, -27, 100),
            new MapFloorBounds("Customs-Third_Floor.svg", "3rd Floor", 17, -100, 7.5, 77, -28, 100),
            new MapFloorBounds("Customs-Third_Floor.svg", "3rd Floor", 240, -85, 7.5, 300, 4, 9.8),
            new MapFloorBounds("Customs-Third_Floor.svg", "3rd Floor", 165, 125, 5.0, 234, 190, 100),
            new MapFloorBounds("Customs-Fourth_Floor.svg", "4th Floor", 237, -85, 9.8, 300, 4, 100),
        ],
        ["Factory-Ground_Floor.svg"] =
        [
            new MapFloorBounds("Factory-Basement.svg", "Tunnels", -65, -64.5, -100, 77.6, 67.2, -1),
            new MapFloorBounds("Factory-Ground_Floor.svg", "Ground Floor", -65, -64.5, -1, 77.6, 67.2, 3),
            new MapFloorBounds("Factory-Second_Floor.svg", "2nd Floor", -65, -64.5, 3, 77.6, 67.2, 6),
            new MapFloorBounds("Factory-Third_Floor.svg", "3rd Floor", -65, -64.5, 6, 77.6, 67.2, 100),
        ],
        ["GroundZero-Ground_Level.svg"] =
        [
            new MapFloorBounds("GroundZero-Underground_Level.svg", "Garage", 43, -100, -100, 117, 190, 21),
            new MapFloorBounds("GroundZero-Underground_Level.svg", "Garage", 117, 49, -100, 143, 80, 21),
            new MapFloorBounds("GroundZero-Ground_Level.svg", "Ground Floor", -99, -124, -100, 249, 364, 100),
            new MapFloorBounds("GroundZero-Second_Floor.svg", "2nd Floor", -99, -124, 28, 249, 364, 32.3),
            new MapFloorBounds("GroundZero-Second_Floor.svg", "2nd Floor", 91, 216, 26, 98, 228, 31),
            new MapFloorBounds("GroundZero-Third_Floor.svg", "3rd Floor", -99, -124, 32.3, 249, 364, 100),
        ],
        ["Icebreaker-Deck_1.svg"] =
        [
            new MapFloorBounds("Icebreaker-Deck_minus_3.svg", "Lower Automation", -17.68, -99.65, -10000, 17.68, 86.66, 8.92),
            new MapFloorBounds("Icebreaker-Deck_minus_2.svg", "Engine Room", -17.68, -99.65, 8.92, 17.68, 86.66, 11.62),
            new MapFloorBounds("Icebreaker-Deck_minus_1.svg", "Fuel Pumps", -17.68, -99.65, 11.62, 17.68, 86.66, 14.32),
            new MapFloorBounds("Icebreaker-Deck_0.svg", "Storage and Security", -17.68, -99.65, 14.32, 17.68, 86.66, 17.03),
            new MapFloorBounds("Icebreaker-Deck_1.svg", "Infirmary", -17.68, -99.65, 17.03, 17.68, 86.66, 20.27),
            new MapFloorBounds("Icebreaker-Deck_2.svg", "Helipad", -17.68, -99.65, 20.27, 17.68, 86.66, 22.65),
            new MapFloorBounds("Icebreaker-Deck_3.svg", "Gym and Canteen", -17.68, -99.65, 22.65, 17.68, 86.66, 25.13),
            new MapFloorBounds("Icebreaker-Deck_4.svg", "Accommodation (Lower)", -17.68, -99.65, 25.13, 17.68, 86.66, 27.83),
            new MapFloorBounds("Icebreaker-Deck_5.svg", "Accommodation (Mid)", -17.68, -99.65, 27.83, 17.68, 86.66, 30.53),
            new MapFloorBounds("Icebreaker-Deck_6.svg", "Accommodation (Upper)", -17.68, -99.65, 30.53, 17.68, 86.66, 33.23),
            new MapFloorBounds("Icebreaker-Deck_7.svg", "Officers Deck", -17.68, -99.65, 33.23, 17.68, 86.66, 35.95),
            new MapFloorBounds("Icebreaker-Deck_8.svg", "Stairs (Blocked)", -17.68, -99.65, 35.95, 17.68, 86.66, 38.68),
            new MapFloorBounds("Icebreaker-Deck_9.svg", "Bridge", -17.68, -99.65, 38.68, 17.68, 86.66, 41.66),
            new MapFloorBounds("Icebreaker-Deck_10.svg", "Bridge Roof", -17.68, -99.65, 41.66, 17.68, 86.66, 10000),
        ],
        ["Interchange-Ground_Level.svg"] =
        [
            new MapFloorBounds("Interchange-Ground_Level.svg", "Ground Floor", -477.51, -446.57, -100, 610.59, 438.49, 100),
            new MapFloorBounds("Interchange-First_Floor.svg", "2nd Floor", -222, -327, 25, 120, 218, 34),
            new MapFloorBounds("Interchange-Second_Floor.svg", "3rd Floor", -222, -443, 34, 120, 218, 100),
        ],
        ["Labs_First_Level.svg"] =
        [
            new MapFloorBounds("Labs_Technical_Level.svg", "Technical", -292, -441, -100, -96, -223, -0.9),
            new MapFloorBounds("Labs_First_Level.svg", "First Level", -292, -441, -0.9, -96, -223, 3),
            new MapFloorBounds("Labs_Second_Level.svg", "Second Level", -271, -422, 3, -101, -270, 100),
        ],
        ["Reserve-Ground_Level.svg"] =
        [
            new MapFloorBounds("Reserve-Bunkers.svg", "Bunkers", -303.5, -275, -100, 292, 271.5, -8),
            new MapFloorBounds("Reserve-Ground_Level.svg", "Ground Level", -303.5, -275, -8, 292, 271.5, 100),
        ],
        ["Shoreline-Ground_Level.svg"] =
        [
            new MapFloorBounds("Shoreline-Underground_Level.svg", "Underground", -237, -104, -100, -137, -68, -5),
            new MapFloorBounds("Shoreline-Underground_Level.svg", "Underground", -268, -163, -100, -234, -134, -5),
            new MapFloorBounds("Shoreline-Ground_Level.svg", "Ground Floor", -1060, -415, -100, 508, 622, 100),
            new MapFloorBounds("Shoreline-Second_Floor.svg", "2nd Floor", -375, -178, -1, -128, -55, 2),
            new MapFloorBounds("Shoreline-Third_Floor.svg", "3rd Floor", -375, -178, 2, -128, -55, 100),
        ],
        ["StreetsOfTarkov-Ground_Level.svg"] =
        [
            new MapFloorBounds("StreetsOfTarkov-Underground_Level.svg", "Underground", 147, 338, -4, 277, 416, 0),
            new MapFloorBounds("StreetsOfTarkov-Underground_Level.svg", "Underground", -15, -25, -5, 39, 33, -2),
            new MapFloorBounds("StreetsOfTarkov-Ground_Level.svg", "Ground Floor", -279, -299, -100, 324, 533, 100),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", 128, 339, 6, 287, 416, 9),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", 128, 335, 6, 152, 460, 9),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", -68, 449, 6, -34, 475, 10),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", -197, 370, 6, -120, 432, 12),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", -175, 477, 6, -160, 491, 10),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", -189, 451, 6, -171, 473, 10),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", 188, 284, 6, 218, 314, 10),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", 107, 283, 6, 132, 294, 10),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", 46, 257, 5.5, 106, 352, 10),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", -156, 265, 3, -77, 305, 6),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", -214, 235, 6, -163, 307, 10),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", -190, 217, 5.5, -157, 235, 8),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", -234, 271, 4.5, -209, 290, 7),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", 31, 198, 6, 88, 240, 9),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", 91, 205, 6, 161, 240, 9),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", 32, 144, 5, 57, 173, 8),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", 31, 60, 3, 59, 140, 6),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", 74, 122, 3.5, 90, 146, 7),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", 99, 118, 3.5, 140, 159, 7),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", 209, 166, 3, 235, 183, 6),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", 180, 91, 1, 197, 127, 4),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", 199, 96, 3, 224, 160, 6),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", 173, 48, -2, 199, 85, 1),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", 241, 45, -2, 253, 62, 1),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", -125, 45, 4, -13, 173, 6.5),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", -171, -89, 4, -14, -7, 6.5),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", -97, -73, 2, 149, -14, 6),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", 39, -160, 8.5, 77, -114, 12),
            new MapFloorBounds("StreetsOfTarkov-Second_Floor.svg", "2nd Floor", -73, -160, 5, -44, -141, 8),
            new MapFloorBounds("StreetsOfTarkov-Third_Floor.svg", "3rd Floor", 128, 339, 9, 287, 416, 12),
            new MapFloorBounds("StreetsOfTarkov-Third_Floor.svg", "3rd Floor", -179, 377, 12, -155, 423, 18),
            new MapFloorBounds("StreetsOfTarkov-Third_Floor.svg", "3rd Floor", -156, 265, 6, -77, 305, 11),
            new MapFloorBounds("StreetsOfTarkov-Third_Floor.svg", "3rd Floor", -234, 271, 7, -209, 290, 10),
            new MapFloorBounds("StreetsOfTarkov-Third_Floor.svg", "3rd Floor", 31, 198, 9, 88, 240, 12),
            new MapFloorBounds("StreetsOfTarkov-Third_Floor.svg", "3rd Floor", 91, 205, 9, 161, 240, 12),
            new MapFloorBounds("StreetsOfTarkov-Third_Floor.svg", "3rd Floor", 31, 60, 6, 59, 140, 9),
            new MapFloorBounds("StreetsOfTarkov-Third_Floor.svg", "3rd Floor", 99, 118, 7, 140, 159, 9),
            new MapFloorBounds("StreetsOfTarkov-Third_Floor.svg", "3rd Floor", 173, 48, 1, 199, 85, 4),
            new MapFloorBounds("StreetsOfTarkov-Third_Floor.svg", "3rd Floor", -125, 45, 6.5, -13, 173, 12),
            new MapFloorBounds("StreetsOfTarkov-Third_Floor.svg", "3rd Floor", -171, -79, 6.5, -14, -5, 12),
            new MapFloorBounds("StreetsOfTarkov-Third_Floor.svg", "3rd Floor", 39, -160, 12, 77, -114, 15),
            new MapFloorBounds("StreetsOfTarkov-Third_Floor.svg", "3rd Floor", -73, -160, 8, -44, -141, 12),
            new MapFloorBounds("StreetsOfTarkov-Fourth_Floor.svg", "4th Floor", -140, 263, 11, -123, 278, 15),
            new MapFloorBounds("StreetsOfTarkov-Fourth_Floor.svg", "4th Floor", -234, 271, 10, -209, 290, 14),
            new MapFloorBounds("StreetsOfTarkov-Fourth_Floor.svg", "4th Floor", 31, 198, 12, 88, 240, 15),
            new MapFloorBounds("StreetsOfTarkov-Fourth_Floor.svg", "4th Floor", 31, 60, 9, 59, 164, 14),
            new MapFloorBounds("StreetsOfTarkov-Fourth_Floor.svg", "4th Floor", 99, 118, 9, 140, 159, 12),
            new MapFloorBounds("StreetsOfTarkov-Fourth_Floor.svg", "4th Floor", 173, 48, 4, 199, 85, 8),
            new MapFloorBounds("StreetsOfTarkov-Fifth_Floor.svg", "5th Floor", 99, 118, 12, 140, 159, 15),
            new MapFloorBounds("StreetsOfTarkov-Fifth_Floor.svg", "5th Floor", 170, 81, 8, 181, 89, 12),
        ],
        ["Woods-Ground_Level.svg"] =
        [
            new MapFloorBounds("Woods-Underground_Level.svg", "Underground", 435, 55, -100, 455, 75, -12.4),
            new MapFloorBounds("Woods-Underground_Level.svg", "Underground", -399, 9, -100, -385, 24, 5.1),
            new MapFloorBounds("Woods-Underground_Level.svg", "Underground", 211, -715, -100, 245, -691, 22.2),
            new MapFloorBounds("Woods-Ground_Level.svg", "Ground Level", -756, -915, -100, 647, 443, 100),
            new MapFloorBounds("Woods-Second_Floor.svg", "2nd Floor", -671, 108, 9.6, -548, 174, 100),
        ],
    };
}
