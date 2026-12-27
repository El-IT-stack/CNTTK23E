# Bai 7 - Lop Van Bac - DTC245200439

Thu muc chua hai solution PubSubDemo va EventDrivenNotificationSystem da duoc ca nhan hoa MSSV.

## Chay RabbitMQ

```powershell
docker run --name edusubmit-rabbitmq --hostname rmq-dtc245200439 --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management
```

## Build

```powershell
cd PubSubDemo
dotnet build
cd ..\EventDrivenNotificationSystem
dotnet build
```

## Anh bai lam

![B1 - RabbitMQ Overview](anh/B1.png)

![B3 - Exchange bindings](anh/B3.png)

![B4 - EduSubmit terminals](anh/B4.png)

![B5 - RabbitMQ connections](anh/B5.png)
