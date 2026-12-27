using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LearnHubAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase6RagCitations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MessageCitations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MessageId = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: true),
                    ChunkId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourceLabel = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    FileName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    PageNumber = table.Column<int>(type: "integer", nullable: false),
                    Excerpt = table.Column<string>(type: "text", maxLength: 4000, nullable: false),
                    Similarity = table.Column<double>(type: "double precision", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MessageCitations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MessageCitations_DocumentChunks_ChunkId",
                        column: x => x.ChunkId,
                        principalTable: "DocumentChunks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_MessageCitations_Documents_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "Documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_MessageCitations_Messages_MessageId",
                        column: x => x.MessageId,
                        principalTable: "Messages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MessageCitations_ChunkId",
                table: "MessageCitations",
                column: "ChunkId");

            migrationBuilder.CreateIndex(
                name: "IX_MessageCitations_DocumentId",
                table: "MessageCitations",
                column: "DocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_MessageCitations_MessageId_SourceLabel",
                table: "MessageCitations",
                columns: new[] { "MessageId", "SourceLabel" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MessageCitations");
        }
    }
}
