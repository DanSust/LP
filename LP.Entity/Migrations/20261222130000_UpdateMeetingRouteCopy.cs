using LP.Entity;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LP.Entity.Migrations;

[DbContext(typeof(ApplicationContext))]
[Migration("20261222130000_UpdateMeetingRouteCopy")]
public sealed class UpdateMeetingRouteCopy : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE [MeetingRouteTexts] SET [Value] = N'С чего начнём наш стендап?' WHERE [Code] = N'step:topic:title';
            UPDATE [MeetingRouteTexts] SET [Value] = N'Выберите тему. Неловкие паузы тоже входят в программу.' WHERE [Code] = N'step:topic:subtitle';
            UPDATE [MeetingRouteTexts] SET [Value] = N'Вопрос без правильного ответа' WHERE [Code] = N'step:question:title';
            UPDATE [MeetingRouteTexts] SET [Value] = N'Можно отвечать честно, смешно или обвинить вопрос.' WHERE [Code] = N'step:question:subtitle';
            UPDATE [MeetingRouteTexts] SET [Value] = N'У вас общий интерес — «{interest}». Совпадение или клуб по интересам уже открыл набор?' WHERE [Code] = N'note:common';
            UPDATE [MeetingRouteTexts] SET [Value] = N'Подобрали темы. Если что, можно обсудить, почему голуби так ходят.' WHERE [Code] = N'note:generic';

            UPDATE [MeetingRouteOptions] SET [Subtitle] = N'Оба это выбрали. Совпадение или вас завербовал один алгоритм?' WHERE [Code] = N'topic:common';
            UPDATE [MeetingRouteOptions] SET [Subtitle] = N'Кто-то отметил это в анкете. Пора выяснить, насколько там всё серьёзно.' WHERE [Code] = N'topic:another';
            UPDATE [MeetingRouteOptions] SET [Title] = N'Пицца с ананасом', [Subtitle] = N'Судить нельзя мириться. Запятую поставите вы.' WHERE [Code] = N'topic:free';
            UPDATE [MeetingRouteOptions] SET [Subtitle] = N'Какой сюжет вы защищали в интернете, будто вам за это платят?' WHERE [Code] = N'topic:fallback';
            UPDATE [MeetingRouteOptions] SET [Subtitle] = N'Где готовы заблудиться, если рядом есть кофе и хорошая компания?' WHERE [Code] = N'topic:fallback2';

            UPDATE [MeetingRouteOptions] SET [Subtitle] = N'Вопрос из анкеты — тут явно есть предыстория.' WHERE [Code] = N'question:profile';
            UPDATE [MeetingRouteOptions] SET [Title] = N'Если бы «{topic}» стало олимпийским видом спорта, за что вам дали бы медаль?', [Subtitle] = N'Отвечать можно без разминки.' WHERE [Code] = N'question:interest';
            UPDATE [MeetingRouteOptions] SET [Title] = N'Какой ваш самый нелепый, но рабочий лайфхак?', [Subtitle] = N'Жюри из двух человек уже готово.' WHERE [Code] = N'question:light1';
            UPDATE [MeetingRouteOptions] SET [Title] = N'Какой бесполезный талант вы готовы показать на бис?', [Subtitle] = N'Фокус с исчезновением выходных тоже считается.' WHERE [Code] = N'question:light2';
            UPDATE [MeetingRouteOptions] SET [Title] = N'Если бы вашу жизнь озвучивал комментатор, что бы он повторял чаще всего?', [Subtitle] = N'Голос комментатора можно выбрать самому.' WHERE [Code] = N'question:light3';
            UPDATE [MeetingRouteOptions] SET [Title] = N'За какую мелочь вы готовы сделать презентацию на 40 слайдов?', [Subtitle] = N'Переходы и графики приветствуются.' WHERE [Code] = N'question:light4';
            UPDATE [MeetingRouteOptions] SET [Title] = N'У вас внезапно свободный день. Какой подозрительно приятный план вы придумаете?', [Subtitle] = N'Рабочий чат можно временно не замечать.' WHERE [Code] = N'question:light5';
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE [MeetingRouteTexts] SET [Value] = N'О чём поговорим?' WHERE [Code] = N'step:topic:title';
            UPDATE [MeetingRouteTexts] SET [Value] = N'Выбрали по вашим интересам — варианты видны обоим.' WHERE [Code] = N'step:topic:subtitle';
            UPDATE [MeetingRouteTexts] SET [Value] = N'Спросите друг друга' WHERE [Code] = N'step:question:title';
            UPDATE [MeetingRouteTexts] SET [Value] = N'Выберите вопрос. Ответы откроются одновременно.' WHERE [Code] = N'step:question:subtitle';
            UPDATE [MeetingRouteTexts] SET [Value] = N'У вас есть общий интерес — «{interest}».' WHERE [Code] = N'note:common';
            UPDATE [MeetingRouteTexts] SET [Value] = N'Подобрали варианты по вашим анкетам.' WHERE [Code] = N'note:generic';

            UPDATE [MeetingRouteOptions] SET [Subtitle] = N'Общий интерес у вас обоих' WHERE [Code] = N'topic:common';
            UPDATE [MeetingRouteOptions] SET [Subtitle] = N'Ещё одна тема из анкет' WHERE [Code] = N'topic:another';
            UPDATE [MeetingRouteOptions] SET [Title] = N'Просто жизнь', [Subtitle] = N'Без сценария, как получится' WHERE [Code] = N'topic:free';
            UPDATE [MeetingRouteOptions] SET [Subtitle] = N'Обсудим любимые истории' WHERE [Code] = N'topic:fallback';
            UPDATE [MeetingRouteOptions] SET [Subtitle] = N'Где мечтаете побывать' WHERE [Code] = N'topic:fallback2';

            UPDATE [MeetingRouteOptions] SET [Subtitle] = N'Из анкеты' WHERE [Code] = N'question:profile';
            UPDATE [MeetingRouteOptions] SET [Title] = N'Что вам больше всего нравится в «{topic}»?', [Subtitle] = N'По вашим интересам' WHERE [Code] = N'question:interest';
            UPDATE [MeetingRouteOptions] SET [Title] = N'Какое воспоминание вы бы повторили?', [Subtitle] = N'Лёгкий старт' WHERE [Code] = N'question:light1';
            UPDATE [MeetingRouteOptions] SET [Title] = N'Чему вы научились в этом году?', [Subtitle] = N'Лёгкий старт' WHERE [Code] = N'question:light2';
            UPDATE [MeetingRouteOptions] SET [Title] = N'Что вас смешит без причины?', [Subtitle] = N'Лёгкий старт' WHERE [Code] = N'question:light3';
            UPDATE [MeetingRouteOptions] SET [Title] = N'Какой маленький ритуал делает ваш день лучше?', [Subtitle] = N'Лёгкий старт' WHERE [Code] = N'question:light4';
            UPDATE [MeetingRouteOptions] SET [Title] = N'Что вы хотели бы попробовать впервые?', [Subtitle] = N'Лёгкий старт' WHERE [Code] = N'question:light5';
            """);
    }
}
