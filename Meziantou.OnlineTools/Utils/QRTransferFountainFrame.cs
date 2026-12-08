namespace Meziantou.OnlineTools.Utils;

public sealed record QRTransferFountainFrame(string TransferId, int Seed, ReadOnlyMemory<byte> Data) : QRTransferFrame(TransferId);
