namespace Meziantou.OnlineTools.Utils;

public sealed record QRTransferHashFrame(string TransferId, int FirstSequence, int LastSequence, string Hash) : QRTransferFrame(TransferId);
