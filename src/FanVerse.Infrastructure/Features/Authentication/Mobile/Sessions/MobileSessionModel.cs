using Microsoft.EntityFrameworkCore;

namespace FanVerse.Infrastructure.Features.Authentication.Mobile.Sessions;

internal static class MobileSessionModel
{
    public static void Configure(ModelBuilder builder)
    {
        var sessions = builder.Entity<MobileSession>();
        sessions.ToTable("MobileSessions", table =>
        {
            table.HasCheckConstraint("CK_MobileSessions_Expiry", """ "AbsoluteExpiresAt" > "CreatedAt" """);
            table.HasCheckConstraint("CK_MobileSessions_Revocation",
                """ ("RevokedAt" IS NULL) = ("RevocationReason" IS NULL) """);
        });
        sessions.HasOne(session => session.User).WithMany().HasForeignKey(session => session.UserId);
        sessions.Property(session => session.RevocationReason).HasMaxLength(32);
        sessions.HasIndex(session => new { session.UserId, session.AbsoluteExpiresAt });
        sessions.HasIndex(session => session.AbsoluteExpiresAt);

        var tokens = builder.Entity<MobileSessionToken>();
        tokens.ToTable("MobileSessionTokens", table =>
        {
            table.HasCheckConstraint("CK_MobileSessionTokens_Digest", """ octet_length("Digest") = 32 """);
            table.HasCheckConstraint("CK_MobileSessionTokens_Expiry", """ "ExpiresAt" > "IssuedAt" """);
            table.HasCheckConstraint("CK_MobileSessionTokens_Lifecycle",
                """
                ("Kind" = 0 AND "Generation" IS NULL AND "ConsumedAt" IS NULL) OR
                ("Kind" = 1 AND "Generation" IS NOT NULL AND "Generation" >= 0)
                """);
        });
        tokens.HasOne(token => token.Session).WithMany().HasForeignKey(token => token.SessionId);
        tokens.HasIndex(token => token.Digest).IsUnique();
        tokens.HasIndex(token => new { token.SessionId, token.Generation }).IsUnique().HasFilter(""" "Kind" = 1 """);
        tokens.HasIndex(token => token.SessionId, "IX_MobileSessionTokens_ActiveRefresh")
            .IsUnique().HasFilter(""" "Kind" = 1 AND "ConsumedAt" IS NULL """);
        tokens.HasIndex(token => token.SessionId);
        tokens.HasIndex(token => token.ExpiresAt);
    }
}
