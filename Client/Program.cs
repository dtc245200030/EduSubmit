using System.Net.Http.Json;

var serverUrl = "http://localhost:5000"; // Đổi theo port thực tế của Server
using var http = new HttpClient { BaseAddress = new Uri(serverUrl) };

Console.WriteLine("=== EduSubmit Console Client ===");
Console.Write("Nhập StudentId (mặc định 1): ");
var studentInput = Console.ReadLine();
var studentId = int.TryParse(studentInput, out var sid) ? sid : 1;

Console.WriteLine("\n1. Lấy danh sách bài tập...");
var assignments = await http.GetStringAsync("/assignments");
Console.WriteLine(assignments);

Console.Write("\nNhập AssignmentId muốn nộp (mặc định 1): ");
var assignInput = Console.ReadLine();
var assignmentId = int.TryParse(assignInput, out var aid) ? aid : 1;

Console.Write("Nhập nội dung bài nộp: ");
var content = Console.ReadLine() ?? "Console.WriteLine(\"Hello Distributed System\");";

Console.WriteLine("\n2. Gửi bài nộp...");
var res = await http.PostAsJsonAsync($"/assignments/{assignmentId}/submissions", new
{
    studentId,
    content
});

Console.WriteLine($"HTTP Status: {(int)res.StatusCode} {res.StatusCode}");
Console.WriteLine(await res.Content.ReadAsStringAsync());

Console.WriteLine("\nChờ 4 giây để Worker chấm bài...");
await Task.Delay(4000);

Console.WriteLine("\n3. Tra cứu lại lịch sử nộp bài:");
var history = await http.GetStringAsync($"/students/{studentId}/submissions");
Console.WriteLine(history);
