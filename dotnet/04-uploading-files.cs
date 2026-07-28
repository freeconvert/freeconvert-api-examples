#:package Newtonsoft.Json@13.0.3
#:package DotNetEnv@3.1.1

using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using DotNetEnv;

await UploadingFiles.Run();

class UploadingFiles
{
    private static readonly HttpClient client = new HttpClient();
    private static string? apiKey;
    private static string? baseUrl;
    private static string? uploadFilePath;

    public static async Task Run()
    {
        try
        {
            // load environment variables from .env file
            Env.Load();

            apiKey = Environment.GetEnvironmentVariable("API_KEY");
            baseUrl = Environment.GetEnvironmentVariable("BASE_URL");
            uploadFilePath = Environment.GetEnvironmentVariable("UPLOAD_FILE_PATH");

            if (string.IsNullOrEmpty(apiKey) || string.IsNullOrEmpty(baseUrl) || string.IsNullOrEmpty(uploadFilePath))
            {
                Console.WriteLine("API_KEY, BASE_URL, or UPLOAD_FILE_PATH not found in environment variables");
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
        Console.WriteLine("=== File Upload Examples ===");
        await UploadExample1();
        await UploadExample2();
    }

    private static async Task UploadExample1()
    {
        Console.WriteLine("Upload example 1 - Direct upload with task creation");

        try
        {
            // Step 1: Create an upload task
            var uploadTaskResponse = await PostAsync($"{baseUrl}/process/import/upload", null);
            var uploadTaskId = uploadTaskResponse?["id"]?.ToString();
            var formInfo = uploadTaskResponse?["result"]?["form"];

            if (string.IsNullOrEmpty(uploadTaskId) || formInfo == null)
            {
                Console.WriteLine("Failed to create upload task");
                return;
            }

            Console.WriteLine($"Created upload task: {uploadTaskId}");

            // Step 2: Upload the file using the form data
            using var formData = new MultipartFormDataContent();
            var parameters = formInfo["parameters"] as JObject;

            if (parameters != null)
            {
                foreach (var param in parameters.Properties())
                {
                    formData.Add(new StringContent(param.Value?.ToString() ?? ""), param.Name);
                }
            }

            // Add the file to upload
            using var fileStream = File.OpenRead(uploadFilePath!);
            formData.Add(new StreamContent(fileStream), "file", Path.GetFileName(uploadFilePath!));

            // Step 3: Submit the form with the file
            var uploadUrl = formInfo["url"]?.ToString();
            if (string.IsNullOrEmpty(uploadUrl))
            {
                Console.WriteLine("Invalid upload URL");
                return;
            }

            var uploadResponse = await client.PostAsync(uploadUrl, formData);
            uploadResponse.EnsureSuccessStatusCode();

            // Step 4: Create a job to process the uploaded file
            var jobPayload = new
            {
                tasks = new
                {
                    myConvert1 = new
                    {
                        operation = "convert",
                        input = uploadTaskId,
                        output_format = "mp3"
                    },
                    myExport1 = new
                    {
                        operation = "export/url",
                        input = "myConvert1",
                        filename = "my-converted-file.mp3"
                    }
                }
            };

            var jobResponse = await PostAsync($"{baseUrl}/process/jobs", jobPayload);
            var jobId = jobResponse?["id"]?.ToString();

            if (string.IsNullOrEmpty(jobId))
            {
                Console.WriteLine("Failed to create job");
                return;
            }

            Console.WriteLine($"Job created: {jobId}");
            await WaitForJobByPolling(jobId);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error in UploadExample1: {ex.Message}");
        }
    }

    private static async Task UploadExample2()
    {
        Console.WriteLine("Upload example 2 - Job with upload task");

        try
        {
            // Step 1: Create a job with an upload task
            var jobPayload = new
            {
                tasks = new
                {
                    myUpload1 = new { operation = "import/upload" },
                    myConvert1 = new
                    {
                        operation = "convert",
                        input = "myUpload1",
                        output_format = "mp3"
                    },
                    myExport1 = new
                    {
                        operation = "export/url",
                        input = "myConvert1",
                        filename = "my-converted-file.mp3"
                    }
                }
            };

            var jobResponse = await PostAsync($"{baseUrl}/process/jobs", jobPayload);
            var jobId = jobResponse?["id"]?.ToString();
            var tasks = jobResponse?["tasks"] as JArray;

            if (string.IsNullOrEmpty(jobId) || tasks == null)
            {
                Console.WriteLine("Failed to create job or get job tasks");
                return;
            }

            Console.WriteLine($"Created job: {jobId}");

            // Step 2: Find the upload task in the job
            JToken? uploadTask = null;
            foreach (var task in tasks)
            {
                if (task?["name"]?.ToString() == "myUpload1")
                {
                    uploadTask = task;
                    break;
                }
            }

            if (uploadTask == null)
            {
                Console.WriteLine("Upload task not found in job");
                return;
            }

            var formInfo = uploadTask["result"]?["form"];
            if (formInfo == null)
            {
                Console.WriteLine("Upload form information not found");
                return;
            }

            // Step 3: Prepare and submit the file upload
            using var formData = new MultipartFormDataContent();
            var parameters = formInfo["parameters"] as JObject;

            if (parameters != null)
            {
                foreach (var param in parameters.Properties())
                {
                    formData.Add(new StringContent(param.Value?.ToString() ?? ""), param.Name);
                }
            }

            using var fileStream = File.OpenRead(uploadFilePath!);
            formData.Add(new StreamContent(fileStream), "file", Path.GetFileName(uploadFilePath!));

            var uploadUrl = formInfo["url"]?.ToString();
            if (string.IsNullOrEmpty(uploadUrl))
            {
                Console.WriteLine("Invalid upload URL");
                return;
            }

            var uploadResponse = await client.PostAsync(uploadUrl, formData);
            uploadResponse.EnsureSuccessStatusCode();

            Console.WriteLine("File uploaded successfully");
            await WaitForJobByPolling(jobId);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error in UploadExample2: {ex.Message}");
        }
    }

    private static async Task WaitForJobByPolling(string jobId)
    {
        Console.WriteLine($"Polling job status for job: {jobId}");

        for (int i = 0; i < 10; i++)
        {
            try
            {
                await Task.Delay(2000);
                var response = await GetAsync($"{baseUrl}/process/jobs/{jobId}");

                if (response == null)
                {
                    Console.WriteLine("Failed to get job status");
                    continue;
                }

                var status = response["status"]?.ToString();
                Console.WriteLine($"Job status: {status}");

                if (status == "completed")
                {
                    var tasks = response["tasks"] as JArray;
                    if (tasks != null)
                    {
                        foreach (var task in tasks)
                        {
                            if (task?["name"]?.ToString() == "myExport1")
                            {
                                var url = task["result"]?["url"]?.ToString();
                                if (!string.IsNullOrEmpty(url))
                                {
                                    Console.WriteLine($"Downloadable converted file URL: {url}");
                                    return;
                                }
                            }
                        }
                    }
                    Console.WriteLine("Job completed but no export URL found");
                    return;
                }
                else if (status == "failed")
                {
                    Console.WriteLine("Job failed");
                    return;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error while polling job status: {ex.Message}");
            }
        }

        Console.WriteLine("Polling timeout - job did not complete in the expected time");
    }

    private static async Task<JObject?> PostAsync(string url, object data)
    {
        var content = new StringContent(
            JsonConvert.SerializeObject(data),
            Encoding.UTF8,
            "application/json"
        );

        var response = await client.PostAsync(url, content);
        response.EnsureSuccessStatusCode();

        var responseContent = await response.Content.ReadAsStringAsync();
        return JsonConvert.DeserializeObject<JObject>(responseContent);
    }

    private static async Task<JObject?> GetAsync(string url)
    {
        var response = await client.GetAsync(url);
        response.EnsureSuccessStatusCode();

        var responseContent = await response.Content.ReadAsStringAsync();
        return JsonConvert.DeserializeObject<JObject>(responseContent);
    }
}
