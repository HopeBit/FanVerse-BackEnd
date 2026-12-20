using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FanVerse.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMobileSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MobileSessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AbsoluteExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevocationReason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MobileSessions", x => x.Id);
                    table.CheckConstraint("CK_MobileSessions_Expiry", " \"AbsoluteExpiresAt\" > \"CreatedAt\" ");
                    table.CheckConstraint("CK_MobileSessions_Revocation", " (\"RevokedAt\" IS NULL) = (\"RevocationReason\" IS NULL) ");
                    table.ForeignKey(
                        name: "FK_MobileSessions_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MobileSessionTokens",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Digest = table.Column<byte[]>(type: "bytea", nullable: false),
                    IssuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ConsumedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Generation = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MobileSessionTokens", x => x.Id);
                    table.CheckConstraint("CK_MobileSessionTokens_Digest", " octet_length(\"Digest\") = 32 ");
                    table.CheckConstraint("CK_MobileSessionTokens_Expiry", " \"ExpiresAt\" > \"IssuedAt\" ");
                    table.CheckConstraint("CK_MobileSessionTokens_Lifecycle", "(\"Kind\" = 0 AND \"Generation\" IS NULL AND \"ConsumedAt\" IS NULL) OR\n(\"Kind\" = 1 AND \"Generation\" IS NOT NULL AND \"Generation\" >= 0)");
                    table.ForeignKey(
                        name: "FK_MobileSessionTokens_MobileSessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "MobileSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MobileSessions_AbsoluteExpiresAt",
                table: "MobileSessions",
                column: "AbsoluteExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_MobileSessions_UserId_AbsoluteExpiresAt",
                table: "MobileSessions",
                columns: new[] { "UserId", "AbsoluteExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_MobileSessionTokens_ActiveRefresh",
                table: "MobileSessionTokens",
                column: "SessionId",
                unique: true,
                filter: " \"Kind\" = 1 AND \"ConsumedAt\" IS NULL ");

            migrationBuilder.CreateIndex(
                name: "IX_MobileSessionTokens_Digest",
                table: "MobileSessionTokens",
                column: "Digest",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MobileSessionTokens_ExpiresAt",
                table: "MobileSessionTokens",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_MobileSessionTokens_SessionId",
                table: "MobileSessionTokens",
                column: "SessionId");

            migrationBuilder.CreateIndex(
                name: "IX_MobileSessionTokens_SessionId_Generation",
                table: "MobileSessionTokens",
                columns: new[] { "SessionId", "Generation" },
                unique: true,
                filter: " \"Kind\" = 1 ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MobileSessionTokens");

            migrationBuilder.DropTable(
                name: "MobileSessions");
        }
    }
}
