using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Pgvector;

#nullable disable

namespace LearnHubAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase5SemanticIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:extensions.vector", ",,");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_DocumentPages_Id_DocumentId",
                table: "DocumentPages",
                columns: new[] { "Id", "DocumentId" });

            migrationBuilder.CreateTable(
                name: "DocumentChunks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentPageId = table.Column<Guid>(type: "uuid", nullable: false),
                    GenerationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChunkIndex = table.Column<int>(type: "integer", nullable: false),
                    Content = table.Column<string>(type: "text", nullable: false),
                    Embedding = table.Column<Vector>(type: "vector(384)", nullable: false),
                    EmbeddingModel = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentChunks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DocumentChunks_DocumentPages_DocumentPageId_DocumentId",
                        columns: x => new { x.DocumentPageId, x.DocumentId },
                        principalTable: "DocumentPages",
                        principalColumns: new[] { "Id", "DocumentId" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DocumentChunks_Documents_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "Documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DocumentIndexStates",
                columns: table => new
                {
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActiveGenerationId = table.Column<Guid>(type: "uuid", nullable: true),
                    InProgressAttemptId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActiveModel = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ChunkCount = table.Column<int>(type: "integer", nullable: false),
                    LastAttemptFailed = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentIndexStates", x => x.DocumentId);
                    table.ForeignKey(
                        name: "FK_DocumentIndexStates_Documents_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "Documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentChunks_DocumentId_GenerationId_ChunkIndex",
                table: "DocumentChunks",
                columns: new[] { "DocumentId", "GenerationId", "ChunkIndex" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DocumentChunks_DocumentPageId_DocumentId",
                table: "DocumentChunks",
                columns: new[] { "DocumentPageId", "DocumentId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DocumentChunks");

            migrationBuilder.DropTable(
                name: "DocumentIndexStates");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_DocumentPages_Id_DocumentId",
                table: "DocumentPages");

            migrationBuilder.AlterDatabase()
                .OldAnnotation("Npgsql:PostgresExtension:extensions.vector", ",,");
        }
    }
}
