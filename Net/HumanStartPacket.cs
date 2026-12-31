using Fika.Core.Networking.LiteNetLib.Utils;

namespace BotPlacementSystemNet;

public struct HumanStartPacket : INetSerializable
{
    public string ProfileId;
    public string PointId;
    public float X;
    public float Y;
    public float Z;

    public void Serialize(NetDataWriter writer)
    {
        writer.Put(ProfileId);
        writer.Put(PointId);
        writer.Put(X);
        writer.Put(Y);
        writer.Put(Z);
    }

    public void Deserialize(NetDataReader reader)
    {
        ProfileId = reader.GetString();
        PointId = reader.GetString();
        X = reader.GetFloat();
        Y = reader.GetFloat();
        Z = reader.GetFloat();
    }
}
