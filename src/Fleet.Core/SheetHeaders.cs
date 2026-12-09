namespace Fleet.Core;

// Column titles of the Google Form answer sheet and the urgency values it produces.
// This file is one of two places in src/ allowed to hold Cyrillic literals (see tech.md, section 17).
public static class SheetHeaders
{
    public static readonly SheetHeaderNames Defaults = new(
        Timestamp: "Отметка времени",
        Vehicle: "ID Автомобиля",
        Category: "Категория неисправности",
        Description: "Описание неисправности",
        Urgency: "Срочность",
        Attachment: "Фото / Видео неисправности");

    public const string DefaultTabName = "Ответы на форму (1)";

    // Order matches Urgency: Low, Medium, High.
    public static readonly IReadOnlyList<string> UrgencyValues = new[] { "Низкая", "Средняя", "Высокая" };
}
