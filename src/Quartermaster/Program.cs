using Quartermaster.Game.Telemetry;

// "telemetry-schema" reads the telemetry definitions out of the game's exe (docs/telemetry.md "The Definitions").
if (args is [SchemaCommand.Name, .. var schemaArguments])
{
    return await SchemaCommand.RunAsync(schemaArguments);
}

// "telemetry-watch" reads the game's telemetry stream and sums up its fields (docs/telemetry.md "Watching the Stream").
if (args is [WatchCommand.Name, .. var watchArguments])
{
    return await WatchCommand.RunAsync(watchArguments);
}

// Running with no command will start the background app.
Console.WriteLine("Quartermaster");
return 0;
