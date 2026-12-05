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
        private const int MaxFilesPerBatch = 20;

        [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = null!;
        [Parameter] public int? VacancyId { get; set; }

        private readonly List<IBrowserFile> _selectedFiles = new();
        private readonly List<UploadItemState> _items = new();
        private bool _isUploading;
        private bool _hasUploaded;
        private bool _isDragOver;
        private int _uploadedCount;
        private CancellationTokenSource? _pollCts;

        private bool HasProcessingItems =>
            _items.Any(i => i.UploadError == null && IsProcessingStatus(i.FileDto?.ParseJobStatusName ?? i.UploadResponse?.ParseJobStatus));

        private void OnDragEnter() => _isDragOver = true;
        private void OnDragLeave() => _isDragOver = false;

        private void OnInputFileChanged(InputFileChangeEventArgs e)
        {
            _isDragOver = false;
            var files = e.GetMultipleFiles(MaxFilesPerBatch);
            if (files.Count == 0) return;

            foreach (var file in files)
            {
                if (_selectedFiles.Count >= MaxFilesPerBatch)
                {
                    Snackbar.Add($"Можно выбрать не более {MaxFilesPerBatch} файлов за раз", Severity.Warning);
                    break;
                }

                var isPdf = file.Name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(file.ContentType, "application/pdf", StringComparison.OrdinalIgnoreCase);
                var isDocx = file.Name.EndsWith(".docx", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(file.ContentType, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", StringComparison.OrdinalIgnoreCase);

                if (!isPdf && !isDocx)
                {
                    Snackbar.Add($"Файл «{file.Name}» пропущен: поддерживаются только PDF и DOCX", Severity.Warning);
                    continue;
                }

                if (file.Size > MaxFileSizeBytes)
                {
                    Snackbar.Add($"Файл «{file.Name}» превышает лимит 10 МБ", Severity.Warning);
                    continue;
                }

                if (_selectedFiles.Any(f => f.Name == file.Name && f.Size == file.Size))
                    continue;

                _selectedFiles.Add(file);
            }
        }

        private void RemoveSelectedFile(IBrowserFile file) => _selectedFiles.Remove(file);

        private async Task UploadAsync()
        {
            if (_selectedFiles.Count == 0 || _isUploading) return;

            _isUploading = true;
            _uploadedCount = 0;
            _items.Clear();

            foreach (var file in _selectedFiles)
            {
                var (resp, err) = await ResumeClient.UploadResumeAsync(file, VacancyId);
                _uploadedCount++;

                var state = new UploadItemState
                {
                    FileName = file.Name,
                    UploadResponse = resp,
                    ResumeFileId = resp?.ResumeFileId,
                    UploadError = err
                };

                if (resp != null)
                {
                    state.FileDto = await ResumeClient.GetByIdAsync(resp.ResumeFileId);
                }

                _items.Add(state);
                await InvokeAsync(StateHasChanged);
            }

            _isUploading = false;
            _hasUploaded = true;

            if (HasProcessingItems)
            {
                _ = PollStatusAsync();
            }
        }

        private async Task RetryItemAsync(UploadItemState item)
        {
            if (!item.ResumeFileId.HasValue || item.IsRetrying) return;

            item.IsRetrying = true;
            var (resp, err) = await ResumeClient.RetryParseAsync(item.ResumeFileId.Value);
            item.IsRetrying = false;

            if (err != null)
            {
                Snackbar.Add(err, Severity.Error);
                return;
            }

            item.UploadResponse = resp;
            if (resp != null)
            {
                var dto = await ResumeClient.GetByIdAsync(resp.ResumeFileId);
                if (dto != null)
                    item.FileDto = dto;
            }

            await InvokeAsync(StateHasChanged);

            if (HasProcessingItems)
            {
                _ = PollStatusAsync();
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
                    var changed = false;
                    foreach (var item in _items)
                    {
                        if (item.UploadError != null || !item.ResumeFileId.HasValue)
                            continue;

                        var currentStatus = item.FileDto?.ParseJobStatusName ?? item.UploadResponse?.ParseJobStatus;
                        if (!IsProcessingStatus(currentStatus))
                            continue;

                        var dto = await ResumeClient.GetByIdAsync(item.ResumeFileId.Value);
                        if (dto != null)
                        {
                            item.FileDto = dto;
                            changed = true;
                        }
                    }

                    if (changed)
                    {
                        await InvokeAsync(StateHasChanged);
                    }

                    if (!HasProcessingItems)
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
            "Требует ручной проверки" => "Не удалось извлечь текст (возможно, скан или повреждённый файл).",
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

        private sealed class UploadItemState
        {
            public string FileName { get; init; } = string.Empty;
            public int? ResumeFileId { get; init; }
            public UploadResumeResponse? UploadResponse { get; set; }
            public ResumeFileDTO? FileDto { get; set; }
            public string? UploadError { get; init; }
            public bool IsRetrying { get; set; }
        }
    }
}
