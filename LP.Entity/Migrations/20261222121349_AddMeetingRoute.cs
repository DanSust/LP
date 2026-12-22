using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LP.Entity.Migrations
{
    /// <inheritdoc />
    public partial class AddMeetingRoute : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MeetingRouteChoices",
                columns: table => new
                {
                    PairLeft = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PairRight = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Step = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    OptionId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeetingRouteChoices", x => new { x.PairLeft, x.PairRight, x.UserId, x.Step });
                });

            migrationBuilder.CreateTable(
                name: "MeetingRouteOptions",
                columns: table => new
                {
                    Code = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Step = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Subtitle = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CitySubtitle = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    InterestKeywords = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeetingRouteOptions", x => x.Code);
                });

            migrationBuilder.CreateTable(
                name: "MeetingRouteTexts",
                columns: table => new
                {
                    Code = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Value = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeetingRouteTexts", x => x.Code);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MeetingRouteChoices_Pair",
                table: "MeetingRouteChoices",
                columns: new[] { "PairLeft", "PairRight" });

            migrationBuilder.InsertData(
                table: "MeetingRouteTexts",
                columns: new[] { "Code", "Value" },
                values: new object[,]
                {
                    { "partner:fallback", "Собеседник" },
                    { "step:topic:title", "О чём поговорим?" },
                    { "step:topic:subtitle", "Выбрали по вашим интересам — варианты видны обоим." },
                    { "step:question:title", "Спросите друг друга" },
                    { "step:question:subtitle", "Выберите вопрос. Ответы откроются одновременно." },
                    { "step:place:title", "Куда пойдём?" },
                    { "step:place:subtitle", "Выберите формат встречи. Адрес не раскрываем до совпадения." },
                    { "hint:same-city", "Вы оба в городе {city}" },
                    { "hint:two-cities", "{first} и {second}" },
                    { "hint:one-city", "Город: {city}" },
                    { "hint:no-city", "Без точного адреса" },
                    { "note:common", "У вас есть общий интерес — «{interest}»." },
                    { "note:generic", "Подобрали варианты по вашим анкетам." }
                });

            migrationBuilder.InsertData(
                table: "MeetingRouteOptions",
                columns: new[] { "Code", "Step", "Kind", "Title", "Subtitle", "CitySubtitle", "InterestKeywords", "SortOrder", "IsActive" },
                values: new object[,]
                {
                    { "topic:common", "topic", "interestCommon", "{interest}", "Общий интерес у вас обоих", null, null, 1, true },
                    { "topic:another", "topic", "interestAnother", "{interest}", "Ещё одна тема из анкет", null, null, 2, true },
                    { "topic:free", "topic", "free", "Просто жизнь", "Без сценария, как получится", null, null, 3, true },
                    { "topic:fallback", "topic", "free", "Книги и фильмы", "Обсудим любимые истории", null, null, 4, true },
                    { "topic:fallback2", "topic", "free", "Путешествия", "Где мечтаете побывать", null, null, 5, true },

                    { "question:profile", "question", "profileQuestion", "{question}", "Из анкеты", null, null, 1, true },
                    { "question:interest", "question", "interestQuestion", "Что вам больше всего нравится в «{topic}»?", "По вашим интересам", null, null, 2, true },
                    { "question:light1", "question", "light", "Какое воспоминание вы бы повторили?", "Лёгкий старт", null, null, 3, true },
                    { "question:light2", "question", "light", "Чему вы научились в этом году?", "Лёгкий старт", null, null, 4, true },
                    { "question:light3", "question", "light", "Что вас смешит без причины?", "Лёгкий старт", null, null, 5, true },
                    { "question:light4", "question", "light", "Какой маленький ритуал делает ваш день лучше?", "Лёгкий старт", null, null, 6, true },
                    { "question:light5", "question", "light", "Что вы хотели бы попробовать впервые?", "Лёгкий старт", null, null, 7, true },

                    { "place:coffee", "place", "cityPlace", "Кофе в центре", "Уютно и на 30 минут · без точного адреса", "Уютно и на 30 минут · {city}", null, 1, true },
                    { "place:walk", "place", "cityPlace", "Прогулка", "Неспешная прогулка · без точной точки", "По городу {city}, если погода хорошая", null, 2, true },
                    { "place:interest:books", "place", "interestPlace", "Книги или кино", "Есть что обсудить рядом", "Есть что обсудить рядом · {city}", "книг;фильм;кино", 3, true },
                    { "place:interest:music", "place", "interestPlace", "Музыкальный вечер", "Небольшой концерт или байт", "Небольшой концерт или байт · {city}", "музык;концерт", 4, true },
                    { "place:interest:travel", "place", "interestPlace", "Выставка или разговор о поездках", "Много тем для разговора", "Много тем для разговора · {city}", "путешеств", 5, true },
                    { "place:interest:active", "place", "interestPlace", "Парк или активный маршрут", "На свежем воздухе", "На свежем воздухе · {city}", "спорт;прогул;парк", 6, true },
                    { "place:interest:default", "place", "interestPlaceDefault", "Небольшая выставка", "Есть что обсудить рядом", "Есть что обсудить рядом · {city}", null, 7, true }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MeetingRouteChoices");

            migrationBuilder.DropTable(
                name: "MeetingRouteOptions");

            migrationBuilder.DropTable(
                name: "MeetingRouteTexts");
        }
    }
}
