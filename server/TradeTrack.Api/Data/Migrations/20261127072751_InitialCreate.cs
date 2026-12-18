using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TradeTrack.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AnalysisCache",
                columns: table => new
                {
                    Source = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Pair = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ProposalJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    GeneratedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnalysisCache", x => new { x.Source, x.Pair });
                });

            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    PasswordHash = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AiUsage",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "int", nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    Calls = table.Column<int>(type: "int", nullable: false),
                    LastCallAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AiUsage", x => new { x.UserId, x.Day });
                    table.CheckConstraint("CK_AiUsage_Calls", "[Calls] >= 0");
                    table.ForeignKey(
                        name: "FK_AiUsage_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CoachPreferences",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "int", nullable: false),
                    FrequentTrades = table.Column<int>(type: "int", nullable: false),
                    WindowMinutes = table.Column<int>(type: "int", nullable: false),
                    ConsecutiveLosses = table.Column<int>(type: "int", nullable: false),
                    LongSessionMinutes = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CoachPreferences", x => x.UserId);
                    table.CheckConstraint("CK_CoachPreferences_Ranges", "[FrequentTrades] BETWEEN 2 AND 100 AND [WindowMinutes] BETWEEN 1 AND 240 AND [ConsecutiveLosses] BETWEEN 2 AND 20 AND [LongSessionMinutes] BETWEEN 15 AND 720");
                    table.ForeignKey(
                        name: "FK_CoachPreferences_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TradingSessions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    StartTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DurationSeconds = table.Column<double>(type: "float", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TradingSessions", x => x.Id);
                    table.CheckConstraint("CK_TradingSessions_State", "([Status] = 'active' AND [EndTime] IS NULL AND [DurationSeconds] IS NULL) OR ([Status] = 'completed' AND [EndTime] IS NOT NULL AND [DurationSeconds] >= 0)");
                    table.CheckConstraint("CK_TradingSessions_Status", "[Status] IN ('active', 'completed')");
                    table.ForeignKey(
                        name: "FK_TradingSessions_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CoachSessionStates",
                columns: table => new
                {
                    SessionId = table.Column<int>(type: "int", nullable: false),
                    DismissedKey = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    BreakUntil = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CoachSessionStates", x => x.SessionId);
                    table.ForeignKey(
                        name: "FK_CoachSessionStates_TradingSessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "TradingSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SessionCheckIns",
                columns: table => new
                {
                    SessionId = table.Column<int>(type: "int", nullable: false),
                    Phase = table.Column<string>(type: "nvarchar(6)", maxLength: 6, nullable: false),
                    Mood = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Stress = table.Column<int>(type: "int", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    RecordedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessionCheckIns", x => new { x.SessionId, x.Phase });
                    table.CheckConstraint("CK_SessionCheckIns_Mood", "[Mood] IN ('Calm', 'Confident', 'Excited', 'Nervous', 'Stressed', 'Frustrated')");
                    table.CheckConstraint("CK_SessionCheckIns_Phase", "[Phase] IN ('before', 'after')");
                    table.CheckConstraint("CK_SessionCheckIns_Stress", "[Stress] BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_SessionCheckIns_TradingSessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "TradingSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Trades",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    SessionId = table.Column<int>(type: "int", nullable: true),
                    Instrument = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Direction = table.Column<string>(type: "nvarchar(4)", maxLength: 4, nullable: false),
                    EntryPrice = table.Column<decimal>(type: "decimal(18,8)", precision: 18, scale: 8, nullable: false),
                    ExitPrice = table.Column<decimal>(type: "decimal(18,8)", precision: 18, scale: 8, nullable: false),
                    PositionSize = table.Column<decimal>(type: "decimal(18,8)", precision: 18, scale: 8, nullable: false),
                    Pnl = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    MarketSession = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Strategy = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Emotion = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    DurationMinutes = table.Column<int>(type: "int", nullable: false),
                    TradeDate = table.Column<string>(type: "char(10)", unicode: false, fixedLength: true, maxLength: 10, nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    IsDemo = table.Column<bool>(type: "bit", nullable: false),
                    Timestamp = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Trades", x => x.Id);
                    table.CheckConstraint("CK_Trades_DemoHasNoSession", "[IsDemo] = 0 OR [SessionId] IS NULL");
                    table.CheckConstraint("CK_Trades_Direction", "[Direction] IN ('BUY', 'SELL')");
                    table.CheckConstraint("CK_Trades_Duration", "[DurationMinutes] >= 0");
                    table.CheckConstraint("CK_Trades_PositivePrices", "[EntryPrice] > 0 AND [ExitPrice] > 0 AND [PositionSize] > 0");
                    table.ForeignKey(
                        name: "FK_Trades_TradingSessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "TradingSessions",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Trades_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AiUsage_Day",
                table: "AiUsage",
                column: "Day");

            migrationBuilder.CreateIndex(
                name: "IX_Trades_SessionId",
                table: "Trades",
                column: "SessionId");

            migrationBuilder.CreateIndex(
                name: "IX_Trades_UserId_IsDemo_TradeDate",
                table: "Trades",
                columns: new[] { "UserId", "IsDemo", "TradeDate" });

            migrationBuilder.CreateIndex(
                name: "IX_TradingSessions_UserId_StartTime",
                table: "TradingSessions",
                columns: new[] { "UserId", "StartTime" });

            migrationBuilder.CreateIndex(
                name: "UX_TradingSessions_OneActivePerUser",
                table: "TradingSessions",
                column: "UserId",
                unique: true,
                filter: "[Status] = 'active'");

            migrationBuilder.CreateIndex(
                name: "IX_Users_Email",
                table: "Users",
                column: "Email",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AiUsage");

            migrationBuilder.DropTable(
                name: "AnalysisCache");

            migrationBuilder.DropTable(
                name: "CoachPreferences");

            migrationBuilder.DropTable(
                name: "CoachSessionStates");

            migrationBuilder.DropTable(
                name: "SessionCheckIns");

            migrationBuilder.DropTable(
                name: "Trades");

            migrationBuilder.DropTable(
                name: "TradingSessions");

            migrationBuilder.DropTable(
                name: "Users");
        }
    }
}
