namespace MksCanControl;

public sealed record Rs485CommandReply(byte[] Packet)
{
    public byte Head => Packet[0];
    public byte SlaveAddress => Packet[1];
    public byte Code => Packet[2];
    public byte? Status => Packet.Length >= 5 ? Packet[3] : null;
    public string Hex => Convert.ToHexString(Packet);
}
