# Hợp đồng thông điệp — gRPC & RabbitMQ

## 1. gRPC (`src/Booking.Contracts/Protos/clinic_schedule.proto`)

- `ClinicScheduleService.GetDoctorSlots(DoctorSlotsRequest) returns (DoctorSlotsReply)`
- `ClinicScheduleService.CheckSlotAvailability(SlotAvailabilityRequest) returns (SlotAvailabilityReply)`
- Giao thức: HTTP/2, Deadline 3 giây phía `Booking.Api`, xử lý `RpcException`.

## 2. Job Queue (Chương 6)

- Queue chính: `appointments.issue-number` (durable, persistent)
- Retry Queue: `appointments.issue-number.retry` (`x-message-ttl = 5000ms`, tối đa 3 lần retry)
- Dead Letter Queue: `appointments.issue-number.dlq` qua exchange `appointments.dlx`

```json
{
  "messageId": "unique-id",
  "appointmentId": "guid",
  "patientId": "guid",
  "doctorId": 1,
  "clinicId": 1,
  "queueDate": "2026-12-23",
  "requestedAt": "2026-12-23T14:00:00Z",
  "correlationId": "corr-id"
}
```

## 3. Topic Exchange Events (Chương 7)

- Exchange: `clinic.queue.events` (type: `topic`, durable)
- Subscriber queue: `notification.queue-events` (bind `queue.#` và `appointment.#`, DLQ: `notification.queue-events.dlq`)
- Routing Keys:
  - `queue.ticket.issued`
  - `queue.turn.called`
  - `queue.turn.updated`
  - `appointment.cancelled`
  - `queue.ticket.completed`
