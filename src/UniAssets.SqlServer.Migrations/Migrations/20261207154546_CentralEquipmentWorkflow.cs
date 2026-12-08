using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UniAssets.SqlServer.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class CentralEquipmentWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ExpectedRoomId",
                table: "InventoryItems",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Resolution",
                table: "InventoryItems",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "ResolvedAssetVersion",
                table: "InventoryItems",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResolvedBy",
                table: "InventoryItems",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AssignedUserIds",
                table: "Inventories",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "OrganizingUnitId",
                table: "Inventories",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "RecordedByIds",
                table: "Inventories",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ResultApprovedAt",
                table: "Inventories",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResultApprovedBy",
                table: "Inventories",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RoomIds",
                table: "Inventories",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SubmittedAt",
                table: "Inventories",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ManagingUnitId",
                table: "Assets",
                type: "nvarchar(80)",
                nullable: false,
                defaultValue: "");

            // Preserve using units, room locations, documents and history. Only add the central custodian.
            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM Units WHERE Id=N'TRUONG')
                    INSERT INTO Units (Id,Name,Type,ParentId,Version)
                    VALUES (N'TRUONG',N'Trường đại học',N'school',NULL,NEWID());
                IF NOT EXISTS (SELECT 1 FROM Units WHERE Id=N'P_THIETBI')
                    INSERT INTO Units (Id,Name,Type,ParentId,Version)
                    VALUES (N'P_THIETBI',N'Phòng Thiết bị',N'office',N'TRUONG',NEWID());
                UPDATE Assets SET ManagingUnitId=N'P_THIETBI';
                UPDATE Inventories SET OrganizingUnitId=N'P_THIETBI', RoomIds=N'["'+CONVERT(nvarchar(36),RoomId)+N'"]';
                UPDATE item SET ExpectedRoomId=inv.RoomId FROM InventoryItems item JOIN Inventories inv ON inv.Id=item.InventoryId;
                UPDATE Inventories SET Review_Stage=N'school_pending' WHERE Status=N'open' AND Review_Stage=N'faculty_pending';
                UPDATE RepairTickets SET Review_Stage=N'school_pending' WHERE Status=N'new' AND Review_Stage=N'faculty_pending';
                UPDATE AssetDisposals SET Review_Stage=N'school_pending' WHERE Status=N'pending' AND Review_Stage=N'faculty_pending';
                -- The existing inventory role becomes the central inventory team. Assignment still gates every write.
                ;WITH ranked AS (SELECT *,ROW_NUMBER() OVER(PARTITION BY UserId,RoleCode ORDER BY Id) AS rn FROM RoleGrants WHERE RoleCode=N'inventory')
                DELETE FROM ranked WHERE rn>1;
                UPDATE RoleGrants SET Scope=N'All',UnitId=NULL WHERE RoleCode=N'inventory';
                -- Reconstruct prior recorders only when there is an actual audit record; do not invent assignments or approvals.
                UPDATE inv SET RecordedByIds=COALESCE((SELECT N'['+STRING_AGG(N'"'+STRING_ESCAPE(a.ActorId,'json')+N'"',N',')+N']'
                    FROM (SELECT DISTINCT ActorId,EntityId FROM AuditEntries WHERE EntityType=N'Inventory'
                        AND Action IN (N'record_line',N'attach',N'extra')) a
                    WHERE a.EntityId=CONVERT(nvarchar(36),inv.Id)),N'[]') FROM Inventories inv;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Assets_ManagingUnitId",
                table: "Assets",
                column: "ManagingUnitId");

            migrationBuilder.AddForeignKey(
                name: "FK_Assets_Units_ManagingUnitId",
                table: "Assets",
                column: "ManagingUnitId",
                principalTable: "Units",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Assets_Units_ManagingUnitId",
                table: "Assets");

            migrationBuilder.DropIndex(
                name: "IX_Assets_ManagingUnitId",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "ExpectedRoomId",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "Resolution",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "ResolvedAssetVersion",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "ResolvedBy",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "AssignedUserIds",
                table: "Inventories");

            migrationBuilder.DropColumn(
                name: "OrganizingUnitId",
                table: "Inventories");

            migrationBuilder.DropColumn(
                name: "RecordedByIds",
                table: "Inventories");

            migrationBuilder.DropColumn(
                name: "ResultApprovedAt",
                table: "Inventories");

            migrationBuilder.DropColumn(
                name: "ResultApprovedBy",
                table: "Inventories");

            migrationBuilder.DropColumn(
                name: "RoomIds",
                table: "Inventories");

            migrationBuilder.DropColumn(
                name: "SubmittedAt",
                table: "Inventories");

            migrationBuilder.DropColumn(
                name: "ManagingUnitId",
                table: "Assets");
        }
    }
}
