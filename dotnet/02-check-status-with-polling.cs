#:package Newtonsoft.Json@13.0.3
#:package DotNetEnv@3.1.1

using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using DotNetEnv;

await CheckStatusWithPolling.Run();

class CheckStatusWithPolling
{
    private static readonly HttpClient client = new HttpClient();
    private static string? apiKey;
    private static string? baseUrl;

    public static async Task Run()
    {
        try
        {
            // load environment variables from .env file
            Env.Load();

            apiKey = Environment.GetEnvironmentVariable("API_KEY");
            baseUrl = Environment.GetEnvironmentVariable("BASE_URL");

            if (string.IsNullOrEmpty(apiKey) || string.IsNullOrEmpty(baseUrl))
            {
                Console.WriteLine("API_KEY or BASE_URL not found in environment variables");
                return;
            }

            // set up HTTP client headers
            client.DefaultRequestHeaders.Add("Accept", "application/json");
            client.DefaultRequestHeaders.Add("Authorization", $"Bearer {apiKey}");

            await RunApp();
        }
        catch (Exception e)
        {
            Console.WriteLine($"Error: {e.Message}");
        }
        finally
        {
            client.Dispose();
        }
    }

    static async Task RunApp()
    {
        Console.WriteLine("=== Check Status with Polling Example ===");
        await PollingExample1();
        await PollingExample2();
    }

    static async Task PollingExample1()
    {
        Console.WriteLine("polling example 1");

        // create a single task and check for its status until completion
        var taskResponse = await PostAsync($"{baseUrl}/process/import/url", new
        {
            url = "https://cdn.freeconvert.com/logo_theme.svg",
            filename = "logo.svg"
        });

        var taskId = taskResponse?.GetValue("id")?.ToString();
        Console.WriteLine($"Task created: {taskId}");

        for (int i = 0; i < 10; i++)
        {
            // need to repeatedly call this API until completion
            await Task.Delay(2000);
            var taskGetResponse = await GetAsync($"{baseUrl}/process/tasks/{taskId}");

            if (taskGetResponse != null)
            {
                var status = taskGetResponse.GetValue("status")?.ToString();
                Console.WriteLine($"Task status: {status}");

                if (status == "completed" || status == "failed")
                {
                    Console.WriteLine($"Polling ended. status: {status}");
                    return;
                }
            }
        }

        Console.WriteLine("Polling timed out.");
    }

    static async Task PollingExample2()
    {
        Console.WriteLine("polling example 2");

        // create a job and check for its status until completion
        var jobResponse = await PostAsync($"{baseUrl}/process/jobs", new
        {
            tasks = new
            {
                myImport1 = new
                {
                    operation = "import/url",
                    url = "https://cdn.freeconvert.com/logo_theme.svg",
                    filename = "logo.svg"
                },
                myConvert1 = new
                {
                    operation = "convert",
                    input = "myImport1",
                    output_format = "jpg",
                    options = new
                    {
                        background = "#FFFFFF"
                    }
                },
                myExport1 = new
                {
                    operation = "export/url",
                    input = "myConvert1",
                    filename = "my-converted-file.jpg"
                }
            }
        });

        var jobId = jobResponse?.GetValue("id")?.ToString();
        Console.WriteLine($"Job created: {jobId}");

        for (int i = 0; i < 10; i++)
        {
            // need to repeatedly call this API until status is 'completed'
            await Task.Delay(2000);
            var jobGetResponse = await GetAsync($"{baseUrl}/process/jobs/{jobId}");

            if (jobGetResponse != null)
            {
                var status = jobGetResponse.GetValue("status")?.ToString();
                Console.WriteLine($"Job status: {status}");

                if (status == "completed" || status == "failed")
                {
                    Console.WriteLine($"Polling ended. status: {status}");

                    if (status == "completed")
                    {
                        // after ensuring job is complete, we can download the desired result
                        var tasks = jobGetResponse.GetValue("tasks") as JArray;
                        var exportTask = tasks?.FirstOrDefault(t => t["name"]?.ToString() == "myExport1");

                        if (exportTask != null)
                        {
                            var downloadUrl = exportTask["result"]?["url"]?.ToString();
                            Console.WriteLine($"Downloadable converted file url: {downloadUrl}");
                        }
                    }
                    return;
                }
            }
        }

        Console.WriteLine("Polling timed out.");
    }

    static async Task<dynamic?> PostAsync(string url, object data)
    {
        var json = JsonConvert.SerializeObject(data);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await client.PostAsync(url, content);
        var responseContent = await response.Content.ReadAsStringAsync();

        return JsonConvert.DeserializeObject(responseContent);
    }

    static async Task<dynamic?> GetAsync(string url)
    {
        var response = await client.GetAsync(url);
        var responseContent = await response.Content.ReadAsStringAsync();

        return JsonConvert.DeserializeObject(responseContent);
    }
}
