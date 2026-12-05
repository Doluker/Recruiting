#nullable enable
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using MudBlazor;
using Recruiting.Shared.DTOs;

namespace Recruiting.Client.Components.Dialogs
{
    public partial class UploadResumeDialog : IDisposable
    {
        private const long MaxFileSizeBytes = 10 * 1024 * 1024;

        [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = null!;
        [Parameter] public int? VacancyId { get; set; }

        private IBrowserFile? _selectedFile;
        private bool _isUploading;
        private bool _isRetrying;
        private bool _isDragOver;
        private UploadResumeResponse? _uploadResponse;
        private ResumeFileDTO? _uploadedFileDto;
        private CancellationTokenSource? _pollCts;

        private void OnDragEnter() => _isDragOver = true;
        private void OnDragLeave() => _isDragOver = false;

        private void OnInputFileChanged(InputFileChangeEventArgs e)
        {
            _isDragOver = false;
            var file = e.File;
            if (file == null) return;

            var isPdf = file.Name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(file.ContentType, "application/pdf", StringComparison.OrdinalIgnoreCase);
            var isDocx = file.Name.EndsWith(".docx", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(file.ContentType, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", StringComparison.OrdinalIgnoreCase);

            if (!isPdf && !isDocx)
            {
                Snackbar.Add("Пожалуйста, выберите файл в формате PDF или DOCX", Severity.Warning);
                return;
            }

            if (file.Size > MaxFileSizeBytes)
            {
                Snackbar.Add("Размер файла не должен превышать 10 МБ", Severity.Warning);
                return;
            }

            _selectedFile = file;
        }

        private async Task UploadAsync()
        {
            if (_selectedFile == null) return;

            _isUploading = true;
            var (resp, err) = await ResumeClient.UploadResumeAsync(_selectedFile, VacancyId);
            _isUploading = false;

            if (err != null)
            {
                Snackbar.Add(err, Severity.Error);
                return;
            }

            await HandleQueuedResponseAsync(resp);
        }

        private async Task RetryAsync()
        {
            if (_uploadedFileDto == null || _isRetrying) return;

            _isRetrying = true;
            var (resp, err) = await ResumeClient.RetryParseAsync(_uploadedFileDto.Id);
            _isRetrying = false;

            if (err != null)
            {
                Snackbar.Add(err, Severity.Error);
                return;
            }

            await HandleQueuedResponseAsync(resp);
        }

        private async Task HandleQueuedResponseAsync(UploadResumeResponse? resp)
        {
            _uploadResponse = resp;
            if (resp == null) return;

            await RefreshStatusAsync();
            if (IsProcessingStatus(_uploadedFileDto?.ParseJobStatusName))
            {
                _ = PollStatusAsync();
            }
        }

        private async Task RefreshStatusAsync()
        {
            if (_uploadResponse == null) return;
            var dto = await ResumeClient.GetByIdAsync(_uploadResponse.ResumeFileId);
            if (dto != null)
            {
                _uploadedFileDto = dto;
                await InvokeAsync(StateHasChanged);
            }
        }

        private async Task PollStatusAsync()
        {
            _pollCts?.Cancel();
            _pollCts?.Dispose();
            _pollCts = new CancellationTokenSource();
            var ct = _pollCts.Token;

            try
            {
                using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(1500));
                while (await timer.WaitForNextTickAsync(ct))
                {
                    await RefreshStatusAsync();
                    if (!IsProcessingStatus(_uploadedFileDto?.ParseJobStatusName))
                    {
                        break;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Диалог закрыт пользователем
            }
        }

        private static bool IsProcessingStatus(string? status) => status is null or "Ожидает" or "В работе";

        private static bool CanRetryStatus(string? status) => status is "Ошибка" or "Требует ручной проверки";

        private static string GetStageDescription(string? status) => status switch
        {
            "Ожидает" => "Файл в очереди, ожидаем свободный обработчик...",
            "В работе" => "Извлекаем текст, скрываем личные данные и запускаем анализ...",
            "Готово" => "Готово! Кандидат сохранён и добавлен в систему.",
            "Требует ручной проверки" => "В PDF нет текстового слоя (возможно, это скан).",
            "Ошибка" => "Произошла ошибка при разборе резюме.",
            _ => "Обработка..."
        };

        private static string GetTerminalIcon(string? status) => status switch
        {
            "Готово" => Icons.Material.Filled.CheckCircle,
            "Ошибка" => Icons.Material.Filled.Error,
            _ => Icons.Material.Filled.Warning
        };

        private static Color GetStatusColor(string? status) => status switch
        {
            "Готово" => Color.Success,
            "Ошибка" => Color.Error,
            "В работе" => Color.Info,
            "Требует ручной проверки" => Color.Warning,
            _ => Color.Default
        };

        private static string FormatFileSize(long bytes)
        {
            if (bytes < 1024) return $"{bytes} Б";
            if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.#} КБ";
            return $"{bytes / (1024.0 * 1024.0):0.##} МБ";
        }

        private void Cancel() => MudDialog.Cancel();

        private void CloseDialog() => MudDialog.Close(DialogResult.Ok(true));

        public void Dispose()
        {
            _pollCts?.Cancel();
            _pollCts?.Dispose();
        }
    }
}
