using Quartermaster;

// The commands are in AppCommands: telemetry-schema and telemetry-watch for the developer
// (docs/telemetry-recording.md "Watching the Stream"), and with no command, the background app.
return await AppCommands.InvokeAsync(args);
