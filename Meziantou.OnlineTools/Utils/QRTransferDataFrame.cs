namespace Meziantou.OnlineTools.Utils;

public sealed record QRTransferDataFrame(string TransferId, int Sequence, ReadOnlyMemory<byte> Data) : QRTransferFrame(TransferId);
