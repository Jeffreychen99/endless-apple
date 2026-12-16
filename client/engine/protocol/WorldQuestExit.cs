namespace Endless.Apple.Protocol;

/// <summary>An unsent, short-lived decision at a type62 quest exit.</summary>
public sealed record WorldQuestExit(int X,int Y,int Scene,int Intent,long Expires);
