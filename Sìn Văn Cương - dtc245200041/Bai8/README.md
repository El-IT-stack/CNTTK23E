# Bai 8 - Bai tap phan tan

- Sinh vien: Sin Van Cuong
- MSSV: dtc245200041
- Project: OpsDemo va EduSubmitCompose

## Ket qua OpsDemo

- O1: solution va MSSV dung chung da tao.
- O8: 2 container OpsDemo healthy, RunMode=docker-compose.
- O9: retry da quan sat 503 va elapsedMs tang.
- O10: jobId 4101/4102 da tao voi Idempotency-Key.
- PT1: khong co khoa tao 2 task (4101) do retry; co khoa key `dtc245200041-bai-01` tra replay=true va khong tao task moi.

## Ket qua EduSubmit

- E5: 4 container, 3 API/RabbitMQ healthy.
- E6: realtime client nap submission 4101 va nhan diem 8.
- PT2: dung grading-worker lam submission 4102-4104 vao hang; khi start lai worker da cham cac submission va phat event.
- PT3: dung RabbitMQ lam submission tra 500; /health van Healthy. Sau khi bat lai RabbitMQ submit 4106 thanh cong.
- PT4: dat `RabbitMq__HostName: localhost` lam worker thoat 139 vi trong container localhost la chinh worker. Da sua lai `rabbitmq`.

## Du doan va giai thich

1. PT1 khong khoa: retry POST co the gui nhieu lan nen tao nhieu task; co khoa: cung Idempotency-Key tra ket qua cu va Replay=true.
2. PT2: hang durably gio giu job khi worker dung; khi worker quay lai no cham theo thu tu.
3. PT3: API van song vi health chi kiem tra tien trinh, nhung Submit phu thuoc vao RabbitMQ nen 500; phu thuoc chung va can health/readiness.
4. PT4: localhost trong container khong tro den RabbitMQ service, nen worker ket noi that bai va thoat.
