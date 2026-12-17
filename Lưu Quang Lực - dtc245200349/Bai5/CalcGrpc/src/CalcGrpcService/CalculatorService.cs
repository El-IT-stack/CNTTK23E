using CalcGrpc;
using Grpc.Core;
public sealed class CalculatorService : Calculator.CalculatorBase {
 public override Task<CalcReply> Add(CalcRequest r,ServerCallContext c)=>Task.FromResult(new CalcReply{Result=r.A+r.B});
 public override Task<CalcReply> Subtract(CalcRequest r,ServerCallContext c)=>Task.FromResult(new CalcReply{Result=r.A-r.B});
 public override Task<CalcReply> Multiply(CalcRequest r,ServerCallContext c)=>Task.FromResult(new CalcReply{Result=r.A*r.B});
 public override Task<CalcReply> Divide(CalcRequest r,ServerCallContext c){if(r.B==0)throw new RpcException(new Status(StatusCode.InvalidArgument,"Khong the chia cho 0."));return Task.FromResult(new CalcReply{Result=r.A/r.B});}
 public override Task<CalcReply> Sqrt(SqrtRequest r,ServerCallContext c){if(r.Value<0)throw new RpcException(new Status(StatusCode.InvalidArgument,"So am khong co can bac hai."));return Task.FromResult(new CalcReply{Result=Math.Sqrt(r.Value)});}
 public override async Task MultiplicationTable(TableRequest r,IServerStreamWriter<TableRow> stream,ServerCallContext c){
  if(r.Number<1||r.Number>9||r.DelayMs<0||r.DelayMs>2000)throw new RpcException(new Status(StatusCode.InvalidArgument,"So phai tu 1 den 9; delay 0..2000."));
  for(int i=1;i<=10;i++){await stream.WriteAsync(new TableRow{Step=i,Line=$"{r.Number} x {i} = {r.Number*i}"});Console.WriteLine($"[Server] da gui dong {i}");if(i<10)await Task.Delay(r.DelayMs,c.CancellationToken);}
 }
 public override async Task Countdown(CountdownRequest r,IServerStreamWriter<CountdownTick> stream,ServerCallContext c){
  if(r.From<0||r.From>60)throw new RpcException(new Status(StatusCode.InvalidArgument,"From 0..60."));
  for(int i=r.From;i>=0;i--){await stream.WriteAsync(new CountdownTick{Value=i});if(i>0)await Task.Delay(1000,c.CancellationToken);}
 }
}
