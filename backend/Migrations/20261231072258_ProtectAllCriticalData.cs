using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiInnovationHub.Api.Migrations
{
    /// <inheritdoc />
    public partial class ProtectAllCriticalData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Communities_Name",
                table: "Communities");

            migrationBuilder.AddColumn<string>(
                name: "IntegrityTag",
                table: "Users",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Title",
                table: "ProjectTasks",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200);

            migrationBuilder.AddColumn<string>(
                name: "IntegrityTag",
                table: "ProjectTasks",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IntegrityTag",
                table: "Projects",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IntegrityTag",
                table: "ProjectMembers",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "FileName",
                table: "ProjectFiles",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(260)",
                oldMaxLength: 260);

            migrationBuilder.AddColumn<string>(
                name: "IntegrityTag",
                table: "ProjectFiles",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IntegrityTag",
                table: "PostComments",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IntegrityTag",
                table: "Notifications",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Title",
                table: "Milestones",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200);

            migrationBuilder.AddColumn<string>(
                name: "IntegrityTag",
                table: "Milestones",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Message",
                table: "MentorshipRequests",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(2000)",
                oldMaxLength: 2000);

            migrationBuilder.AddColumn<string>(
                name: "IntegrityTag",
                table: "MentorshipRequests",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IntegrityTag",
                table: "LoginChallenges",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Message",
                table: "InvestmentInterests",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(2000)",
                oldMaxLength: 2000);

            migrationBuilder.AlterColumn<string>(
                name: "Amount",
                table: "InvestmentInterests",
                type: "text",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,2)",
                oldPrecision: 18,
                oldScale: 2,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IntegrityTag",
                table: "InvestmentInterests",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IntegrityTag",
                table: "Ideas",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IntegrityTag",
                table: "ContentReports",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IntegrityTag",
                table: "CommunityPosts",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Communities",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(120)",
                oldMaxLength: 120);

            migrationBuilder.AddColumn<string>(
                name: "IntegrityTag",
                table: "Communities",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NameIndex",
                table: "Communities",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IntegrityTag",
                table: "Comments",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IntegrityTag",
                table: "ChallengeSubmissions",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Title",
                table: "Challenges",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200);

            migrationBuilder.AddColumn<string>(
                name: "IntegrityTag",
                table: "Challenges",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IntegrityTag",
                table: "ActivityLogs",
                type: "character varying(44)",
                maxLength: 44,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Communities_NameIndex",
                table: "Communities",
                column: "NameIndex",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Communities_NameIndex",
                table: "Communities");

            migrationBuilder.DropColumn(
                name: "IntegrityTag",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "IntegrityTag",
                table: "ProjectTasks");

            migrationBuilder.DropColumn(
                name: "IntegrityTag",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "IntegrityTag",
                table: "ProjectMembers");

            migrationBuilder.DropColumn(
                name: "IntegrityTag",
                table: "ProjectFiles");

            migrationBuilder.DropColumn(
                name: "IntegrityTag",
                table: "PostComments");

            migrationBuilder.DropColumn(
                name: "IntegrityTag",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "IntegrityTag",
                table: "Milestones");

            migrationBuilder.DropColumn(
                name: "IntegrityTag",
                table: "MentorshipRequests");

            migrationBuilder.DropColumn(
                name: "IntegrityTag",
                table: "LoginChallenges");

            migrationBuilder.DropColumn(
                name: "IntegrityTag",
                table: "InvestmentInterests");

            migrationBuilder.DropColumn(
                name: "IntegrityTag",
                table: "Ideas");

            migrationBuilder.DropColumn(
                name: "IntegrityTag",
                table: "ContentReports");

            migrationBuilder.DropColumn(
                name: "IntegrityTag",
                table: "CommunityPosts");

            migrationBuilder.DropColumn(
                name: "IntegrityTag",
                table: "Communities");

            migrationBuilder.DropColumn(
                name: "NameIndex",
                table: "Communities");

            migrationBuilder.DropColumn(
                name: "IntegrityTag",
                table: "Comments");

            migrationBuilder.DropColumn(
                name: "IntegrityTag",
                table: "ChallengeSubmissions");

            migrationBuilder.DropColumn(
                name: "IntegrityTag",
                table: "Challenges");

            migrationBuilder.DropColumn(
                name: "IntegrityTag",
                table: "ActivityLogs");

            migrationBuilder.AlterColumn<string>(
                name: "Title",
                table: "ProjectTasks",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AlterColumn<string>(
                name: "FileName",
                table: "ProjectFiles",
                type: "character varying(260)",
                maxLength: 260,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AlterColumn<string>(
                name: "Title",
                table: "Milestones",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AlterColumn<string>(
                name: "Message",
                table: "MentorshipRequests",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AlterColumn<string>(
                name: "Message",
                table: "InvestmentInterests",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AlterColumn<decimal>(
                name: "Amount",
                table: "InvestmentInterests",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Name",
                table: "Communities",
                type: "character varying(120)",
                maxLength: 120,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AlterColumn<string>(
                name: "Title",
                table: "Challenges",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.CreateIndex(
                name: "IX_Communities_Name",
                table: "Communities",
                column: "Name",
                unique: true);
        }
    }
}
