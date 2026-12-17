using var http = new HttpClient { BaseAddress = new Uri(args.FirstOrDefault() ?? "http://localhost:5200") };
await GraphqlClient.SendAsync(http, "{ books { id title } }");
await GraphqlClient.SendAsync(http, "{ books { id title author year genre } }");
await GraphqlClient.SendAsync(http, "{ books { id price } }");
