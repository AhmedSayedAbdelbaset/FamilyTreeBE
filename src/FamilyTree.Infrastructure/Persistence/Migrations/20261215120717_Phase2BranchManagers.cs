using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FamilyTree.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase2BranchManagers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BranchManagers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FamilyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PersonId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Email = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CodeHash = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CodeStamp = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RemovedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BranchManagers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BranchManagers_Families_FamilyId",
                        column: x => x.FamilyId,
                        principalTable: "Families",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_BranchManagers_Persons_PersonId",
                        column: x => x.PersonId,
                        principalTable: "Persons",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ManagedBranches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ManagerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HeadPersonId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManagedBranches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ManagedBranches_BranchManagers_ManagerId",
                        column: x => x.ManagerId,
                        principalTable: "BranchManagers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ManagedBranches_Persons_HeadPersonId",
                        column: x => x.HeadPersonId,
                        principalTable: "Persons",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_BranchManagers_FamilyId_PersonId",
                table: "BranchManagers",
                columns: new[] { "FamilyId", "PersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_BranchManagers_PersonId",
                table: "BranchManagers",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_ManagedBranches_HeadPersonId",
                table: "ManagedBranches",
                column: "HeadPersonId");

            migrationBuilder.CreateIndex(
                name: "IX_ManagedBranches_ManagerId_HeadPersonId",
                table: "ManagedBranches",
                columns: new[] { "ManagerId", "HeadPersonId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ManagedBranches");

            migrationBuilder.DropTable(
                name: "BranchManagers");
        }
    }
}
