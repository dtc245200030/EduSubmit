using Microsoft.AspNetCore.SignalR;

namespace NotificationService.Hubs;

public class NotificationHub : Hub
{
    public async Task JoinStudentGroup(int studentId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, $"student-{studentId}");
    }

    public async Task LeaveStudentGroup(int studentId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"student-{studentId}");
    }
}
