namespace Eventora_Project.Services
{
    public interface IEventStatusNotificationSender
    {
        Task SendStatusChangedAsync(
            string? societyHeadId,
            string? eventTitle,
            string status,
            CancellationToken cancellationToken = default);
    }
}
