# Известные баги (найдены при проверке на двух телефонах)

Зафиксировано 2026-12-25. Оба бага исправлены 2026-12-26.

## 1. Фотографии в чате не отображаются и не разворачиваются — ИСПРАВЛЕНО

- Причина: `ChatViewModel.ChatMessageItem` терял `AttachmentId`, в `ChatPage.xaml` для вложений
  рисовалась иконка «вложение», загрузка медиа (`DuetApi.GetMediaContentAsync`) нигде не вызывалась.
- Решение: добавлен `Duet.App/Services/MediaCacheService.cs` (кеш байтов и один запрос на `attachmentId`),
  `ChatMessageItem.Preview` с асинхронной подгрузкой, `<Image>` в `ChatPage.xaml` и полноэкранный
  `Duet.App/Pages/PhotoViewerPage.xaml` (одиночный тап по превью, закрытие тапом/кнопкой).

## 2. Разовое событие повторяется во всех последующих днях — ИСПРАВЛЕНО

- Причина: `Duet.Shared/RruleExpander.cs` инициализировал `freq = "DAILY"` до проверки `Rrule`
  на пустоту, поэтому событие без `RRULE` разворачивалось на каждый день от даты начала.
- Решение: ранний возврат единственного вхождения при пустом `Rrule`, учёт `COUNT` по всем
  сгенерированным вхождениям; добавлены тесты `OneTimeEvent_WithoutRrule_AppearsOnlyOnItsStartDate`
  и `Count_IsHonoredForPartialWindow` в `tests/Duet.Domain.Tests/RruleExpanderTests.cs`.
