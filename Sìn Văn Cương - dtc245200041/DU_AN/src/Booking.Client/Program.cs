using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Booking.Contracts;
using Microsoft.AspNetCore.SignalR.Client;

// Console Client kiểm thử toàn bộ luồng E2E: Login -> REST -> gRPC Slots -> 202 Accepted -> SignalR TicketIssued -> Call Next
var apiBaseUrl = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5225";
var hubBaseUrl = args.Length > 1 ? args[1].TrimEnd('/') : "http://localhost:5202/hubs/queue";

using var http = new HttpClient { BaseAddress = new Uri(apiBaseUrl) };

// 1. Đăng nhập bệnh nhân demo
var loginRes = await http.PostAsJsonAsync("/auth/login", new LoginRequest("benhnhan@antam.vn", "Patient@123"));
if (!loginRes.IsSuccessStatusCode)
{
    Console.WriteLine($"Đăng nhập thất bại: {(int)loginRes.StatusCode}");
    return;
}
var auth = await loginRes.Content.ReadFromJsonAsync<AuthResponse>();
http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
Console.WriteLine($"Đăng nhập thành công: {auth.User.FullName}");

// 2. Kết nối SignalR Hub (/hubs/queue trên Notification.Api)
await using var connection = new HubConnectionBuilder()
    .WithUrl(hubBaseUrl, o => o.AccessTokenProvider = () => Task.FromResult<string?>(auth.AccessToken))
    .WithAutomaticReconnect()
    .Build();

var ticketTcs = new TaskCompletionSource<QueueDomainEvent>();
connection.On<QueueDomainEvent>("QueueTicketIssued", evt =>
{
    Console.WriteLine($"[SignalR] Đã cấp số: {evt.TicketCode} (Appointment={evt.AppointmentId})");
    ticketTcs.TrySetResult(evt);
});
connection.On<QueueDomainEvent>("NowServingChanged", evt =>
{
    Console.WriteLine($"[SignalR] Phòng BS #{evt.DoctorId} đang mời: {evt.TicketCode}");
});

try
{
    await connection.StartAsync();
    await connection.InvokeAsync("WatchMyPatientChannel");
    await connection.InvokeAsync("WatchDoctorQueue", 1);
    Console.WriteLine("Đã kết nối SignalR Notification.Api.");
}
catch (Exception ex)
{
    Console.WriteLine($"Chưa kết nối được SignalR ({ex.Message}) — tiếp tục kiểm thử REST/Polling.");
}

// 3. Tra cứu danh sách bác sĩ & khung giờ (REST -> gRPC)
var doctors = await http.GetFromJsonAsync<List<DoctorDto>>("/doctors");
var doctor = doctors?.FirstOrDefault();
if (doctor is null) { Console.WriteLine("Không có bác sĩ nào."); return; }
Console.WriteLine($"Bác sĩ: {doctor.FullName} ({doctor.Specialty}) - Đang phục vụ: {doctor.CurrentServingCode}");

var slots = await http.GetFromJsonAsync<List<TimeSlotDto>>($"/doctors/{doctor.Id}/slots");
var freeSlot = slots?.FirstOrDefault(s => !s.IsBooked);
if (freeSlot is null) { Console.WriteLine("Không còn khung giờ trống."); return; }

// 4. Đặt lịch khám (POST /appointments -> 202 Accepted)
var bookRes = await http.PostAsJsonAsync("/appointments", new CreateAppointmentRequest(doctor.Id, freeSlot.Id, "Kiểm thử E2E"));
if (bookRes.StatusCode != HttpStatusCode.Accepted)
{
    Console.WriteLine($"Đặt lịch lỗi {(int)bookRes.StatusCode}: {await bookRes.Content.ReadAsStringAsync()}");
    return;
}

var accepted = await bookRes.Content.ReadFromJsonAsync<AppointmentAcceptedResponse>();
Console.WriteLine($"Đã tiếp nhận (202): AppointmentId={accepted!.AppointmentId}, Status={accepted.Status}");

// 5. Chờ RabbitMQ Worker cấp số qua SignalR hoặc fallback REST polling
if (connection.State == HubConnectionState.Connected)
{
    await Task.WhenAny(ticketTcs.Task, Task.Delay(TimeSpan.FromSeconds(8)));
}
var finalApp = await http.GetFromJsonAsync<AppointmentDto>($"/appointments/{accepted.AppointmentId}");
Console.WriteLine($"Trạng thái lịch hẹn hiện tại: {finalApp?.Status}, TicketCode={finalApp?.TicketCode ?? "(chưa cấp - hãy bật RabbitMQ & Queue.Worker)"}");
