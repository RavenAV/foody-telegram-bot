// See https://aka.ms/new-console-template for more information
using FoodyTelegramBot;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
    //.AddJsonFile(Path.Combine(hostEnvironment.ContentRootPath, "appsettings.json"), optional: false, reloadOnChange: true)
    .Build();

Console.WriteLine("Starting FoodyTelegramBot...");
var bot = new Bot(configuration);
bot.Start().GetAwaiter().GetResult();
