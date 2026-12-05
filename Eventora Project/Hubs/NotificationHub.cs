using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Eventora_Project.Hubs
{
    [Authorize(Roles = "SocietyHead")]
    public class NotificationHub : Hub
    {
    }
}
