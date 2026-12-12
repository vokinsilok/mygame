namespace DevGame.Launcher;

public sealed record CharacterAppearance(int CatalogRevision, string Sex, string BodyId, string OutfitId, string HairId, string ToneId)
{
    public static CharacterAppearance Male { get; } = new(1, "male", "human.male.base.v1", "outfit.male.starter.v1", "hair.male.short.v1", "skin.neutral.v1");
}
public sealed record CharacterProfile(string Type, int SchemaVersion, Guid CharacterId, string RpUid, long Revision, string GivenName, string FamilyName, string CallSign, string Biography, CharacterAppearance Appearance, long CreatedAt, long UpdatedAt);
public sealed record CharacterBrief(Guid CharacterId, string DisplayName);
public sealed record CharacterList(string Type, int SchemaVersion, CharacterBrief[] Characters, string? NextCursor);
public sealed record CharacterDraft(string GivenName, string FamilyName, string CallSign, string Biography);
internal sealed record CharacterPlayerSession(string Type, int SchemaVersion, Guid PlayerSessionId, string Environment, string ServerId, long IdentityValidUntil, Guid? SelectedCharacterId, string GameState, string PlayerCredential);
internal sealed record CharacterPlayerState(string Type, int SchemaVersion, Guid PlayerSessionId, string Environment, string ServerId, long IdentityValidUntil, Guid? SelectedCharacterId, string GameState);
internal sealed record CharacterError(string Type, int SchemaVersion, string Code, Guid CorrelationId, bool Retryable, string Outcome);
internal sealed record CharacterMutation(string Method, string Path, byte[] Bytes, Guid OperationId);
