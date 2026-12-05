using Eventora_Project.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace Eventora_Project.Services
{
    public class EventStatusNotificationSender : IEventStatusNotificationSender
    {
        private const string ClientMethod = "ReceiveEventStatusNotification";

        private readonly IHubContext<NotificationHub> _hubContext;
        private readonly ILogger<EventStatusNotificationSender> _logger;

        public EventStatusNotificationSender(
            IHubContext<NotificationHub> hubContext,
            ILogger<EventStatusNotificationSender> logger)
        {
            _hubContext = hubContext;
            _logger = logger;
        }

        public async Task SendStatusChangedAsync(
            string? societyHeadId,
            string? eventTitle,
            string status,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(societyHeadId))
            {
                _logger.LogWarning(
                    "Event status notification was skipped because the society head ID was empty.");
                return;
            }

            var title = string.IsNullOrWhiteSpace(eventTitle) ? "Your event" : eventTitle;
            var normalizedStatus = status.Equals("Approved", StringComparison.OrdinalIgnoreCase)
                ? "Approved"
                : status.Equals("Rejected", StringComparison.OrdinalIgnoreCase)
                    ? "Rejected"
                    : status;

            var message = normalizedStatus switch
            {
                "Approved" => $"Your event \"{title}\" has been approved.",
                "Rejected" => $"Your event \"{title}\" has been rejected.",
                _ => $"Your event \"{title}\" status changed to {normalizedStatus}."
            };

            try
            {
                await _hubContext.Clients
                    .User(societyHeadId)
                    .SendAsync(
                        ClientMethod,
                        new
                        {
                            notificationId = Guid.NewGuid().ToString("N"),
                            title,
                            status = normalizedStatus,
                            message,
                            occurredAt = DateTimeOffset.UtcNow
                        },
                        cancellationToken);
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Failed to send an event status notification to the society head.");
            }
        }
    }
}
