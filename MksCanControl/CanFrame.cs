namespace MksCanControl;

public sealed record CanFrame(int Id, byte[] Data)
{
    public override string ToString()
    {
        var bytes = string.Join(" ", Data.Select(static b => b.ToString("X2")));
        return $"0x{Id:X3} [{Data.Length}] {bytes}";
    }
}
