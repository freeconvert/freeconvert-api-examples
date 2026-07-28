#:package Newtonsoft.Json@13.0.3
#:package DotNetEnv@3.1.1

using System.Text;
using Newtonsoft.Json;
using DotNetEnv;

await TasksAndJobs.Run();

class TasksAndJobs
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
        Console.WriteLine("=== Tasks and Jobs Example ===");

        // create a single task
        var task1Response = await PostAsync($"{baseUrl}/process/import/url", new
        {
            url = "https://cdn.freeconvert.com/logo_theme.svg",
            filename = "logo.svg"
        });

        var task1Id = task1Response?.GetValue("id")?.ToString();
        Console.WriteLine($"Created task1: {task1Id}");

        // create a group of tasks inside a Job
        var job1Response = await PostAsync($"{baseUrl}/process/jobs", new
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
                        background = "#FFFFFF",
                        image_custom_width = 100,
                        image_custom_height = 100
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

        Console.WriteLine($"Created job1: {job1Response?.GetValue("id")}");

        // create a single task referring to another task
        var convertTaskResponse = await PostAsync($"{baseUrl}/process/convert", new
        {
            input = task1Id,
            output_format = "jpg",
            options = new
            {
                background = "#FFFFFF"
            }
        });

        Console.WriteLine($"Created task2: {convertTaskResponse?.GetValue("id")}");

        // create a job referring to another task
        var job2Response = await PostAsync($"{baseUrl}/process/jobs", new
        {
            tasks = new
            {
                myConvert1 = new
                {
                    operation = "convert",
                    input = task1Id,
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

        Console.WriteLine($"Created job2: {job2Response?.GetValue("id")}");
    }

    static async Task<dynamic?> PostAsync(string url, object data)
    {
        var json = JsonConvert.SerializeObject(data);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await client.PostAsync(url, content);
        var responseContent = await response.Content.ReadAsStringAsync();

        return JsonConvert.DeserializeObject(responseContent);
    }
}
