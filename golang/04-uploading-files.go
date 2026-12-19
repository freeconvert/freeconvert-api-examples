package main

import (
	"bytes"
	"encoding/json"
	"fmt"
	"io"
	"mime/multipart"
	"net/http"
	"os"
	"time"

	"github.com/joho/godotenv"
)

// You can generate FreeConvert API key from your user account dashboard.
// Read more at FreeConvert API reference docs: https://www.freeconvert.com/api/v1/
var apiKey string

// FreeConvert API base URL
var baseURL string

// The file to upload, in the current folder
const filePath = "myvideo.mp4"

// Job represents a job containing multiple tasks
type Job struct {
	ID     string     `json:"id"`
	Status string     `json:"status"`
	Tasks  []Task     `json:"tasks"`
	Result *JobResult `json:"result,omitempty"`
}

// If a job failed, it contains the error reason, including an error code and message.
type JobResult struct {
	ErrorCode string `json:"errorCode"`
	Msg       string `json:"msg"`
}

// Task represents a single task in the FreeConvert API
type Task struct {
	ID     string      `json:"id"`
	Name   string      `json:"name"`
	Status string      `json:"status"`
	Result *TaskResult `json:"result,omitempty"`
}

type TaskResult struct {
	URL       string          `json:"url"`
	Size      int             `json:"size"`
	Form      *TaskResultForm `json:"form"`
	ErrorCode string          `json:"errorCode"`
	Msg       string          `json:"msg"`
}

// TaskResultForm represents the form data required for uploading a file in the "import/upload" task of the FreeConvert API.
// This struct contains the upload URL and any additional parameters needed for the file upload process.
// For more details, see: https://www.freeconvert.com/api/v1/#upload
type TaskResultForm struct {
	URL        string                 `json:"url"`
	Parameters map[string]interface{} `json:"parameters"`
}

// Helper for FreeConvert API requests
func freeconvertRequest(method, endpoint string, body interface{}) (*http.Response, error) {
	var buf io.Reader
	if body != nil {
		b, err := json.Marshal(body)
		if err != nil {
			return nil, err
		}
		buf = bytes.NewBuffer(b)
	}
	req, err := http.NewRequest(method, baseURL+endpoint, buf)
	if err != nil {
		return nil, err
	}
	req.Header.Set("Content-Type", "application/json")
	req.Header.Set("Accept", "application/json")
	req.Header.Set("Authorization", "Bearer "+apiKey)
	client := &http.Client{}
	return client.Do(req)
}

// creates a job with multiple tasks
func createJob(tasks map[string]interface{}) (Job, error) {
	reqBody := map[string]interface{}{
		"tasks": tasks,
	}

	resp, err := freeconvertRequest("POST", "/process/jobs", reqBody)
	if err != nil {
		return Job{}, err
	}
	defer resp.Body.Close()

	var job Job
	if err := json.NewDecoder(resp.Body).Decode(&job); err != nil {
		return Job{}, err
	}

	return job, nil
}

// Helper to upload a file with form fields to a given URL
func uploadFileWithForm(url string, params map[string]interface{}, filePath string) error {
	var formBuf bytes.Buffer
	writer := multipart.NewWriter(&formBuf)
	for k, v := range params {
		writer.WriteField(k, fmt.Sprintf("%v", v))
	}
	file, err := os.Open(filePath)
	if err != nil {
		return err
	}
	defer file.Close()
	part, err := writer.CreateFormFile("file", file.Name())
	if err != nil {
		return err
	}
	if _, err := io.Copy(part, file); err != nil {
		return err
	}
	writer.Close()

	req, err := http.NewRequest("POST", url, &formBuf)
	if err != nil {
		return err
	}
	req.Header.Set("Content-Type", writer.FormDataContentType())
	client := &http.Client{}
	resp, err := client.Do(req)
	if err != nil {
		return err
	}
	resp.Body.Close()
	return nil
}

// Helper to create a job for conversion
func createJobWithImportTaskId(importTaskIdOrName string) (string, error) {
	reqBody := map[string]interface{}{
		"tasks": map[string]interface{}{
			"myConvert1": map[string]interface{}{
				"operation":     "convert",
				"input":         importTaskIdOrName,
				"output_format": "mp3",
			},
			"myExport1": map[string]interface{}{
				"operation": "export/url",
				"input":     "myConvert1",
				"filename":  "my-converted-file.mp3",
			},
		},
	}
	createdJob, err := freeconvertRequest("POST", "/process/jobs", reqBody)
	if err != nil {
		return "", err
	}
	defer createdJob.Body.Close()
	var job Job
	if err := json.NewDecoder(createdJob.Body).Decode(&job); err != nil {
		return "", err
	}
	fmt.Println("Job created", job.ID)
	return job.ID, nil
}

// Function to check job status and handle results or errors
// Poll for job status until completed or failed
func waitForJobByPolling(jobId string) error {
	for i := 0; i < 10; i++ {
		time.Sleep(2 * time.Second)
		resp, err := freeconvertRequest("GET", "/process/jobs/"+jobId, nil)
		if err != nil {
			return err
		}
		var job Job
		if err := json.NewDecoder(resp.Body).Decode(&job); err != nil {
			resp.Body.Close()
			return err
		}
		resp.Body.Close()
		if job.Status == "completed" {
			for _, t := range job.Tasks {
				if t.Name == "myExport1" {
					fmt.Println("Downloadable converted file url:", t.Result.URL)
				}
			}
			return nil
		} else if job.Status == "failed" {
			return fmt.Errorf("job failed")
		}
	}
	return fmt.Errorf("poll timeout")
}

// ----------- Upload Example 1: Create upload task, upload file, then create job -----------
func uploadExample1(filePath string) error {
	fmt.Println("upload example 1")

	// Step 1: Create an import/upload task
	resp, err := freeconvertRequest("POST", "/process/import/upload", nil)
	if err != nil {
		return err
	}
	defer resp.Body.Close()
	var createdTask Task
	if err := json.NewDecoder(resp.Body).Decode(&createdTask); err != nil {
		return err
	}
	uploadTaskId := createdTask.ID
	uploaderForm := createdTask.Result.Form
	fmt.Println("Created task", uploadTaskId)

	// Step 2: Attach required form parameters and the file, then upload
	if err := uploadFileWithForm(uploaderForm.URL, uploaderForm.Parameters, filePath); err != nil {
		return err
	}

	// Step 3: Use the uploaded file in a job
	jobID, err := createJobWithImportTaskId(uploadTaskId)
	if err != nil {
		return err
	}
	// Step 4: Wait for job completion
	return waitForJobByPolling(jobID)
}

// ----------- Upload Example 2: Upload file as part of job -----------
func uploadExample2(filePath string) error {
	fmt.Println("upload example 2")

	// Step 1: Create a job with import/upload as a task
	tasks := map[string]interface{}{
		"myUpload1": map[string]interface{}{
			"operation": "import/upload",
		},
		"myConvert1": map[string]interface{}{
			"operation":     "convert",
			"input":         "myUpload1",
			"output_format": "mp3",
		},
		"myExport1": map[string]interface{}{
			"operation": "export/url",
			"input":     "myConvert1",
			"filename":  "my-converted-file.mp3",
		},
	}

	job, err := createJob(tasks)
	if err != nil {
		fmt.Println("Error creating job:", err)
		return err
	}
	fmt.Println("Job created", job.ID)

	// Step 2: Find the upload task and get its form
	var uploadFormURL string
	var uploadFormParams map[string]interface{}
	for _, t := range job.Tasks {
		if t.Name == "myUpload1" {
			uploadFormURL = t.Result.Form.URL
			uploadFormParams = t.Result.Form.Parameters
			break
		}
	}
	if uploadFormURL == "" {
		return fmt.Errorf("upload form not found in job tasks")
	}

	// Step 3: Attach required form parameters and the file, then upload
	if err := uploadFileWithForm(uploadFormURL, uploadFormParams, filePath); err != nil {
		return err
	}

	// Step 4: Wait for job completion
	return waitForJobByPolling(job.ID)
}

func main() {
	// Load environment variables from .env file
	err := godotenv.Load()
	if err != nil {
		fmt.Println("Error loading .env file:", err)
		return
	}

	apiKey = os.Getenv("API_KEY")
	baseURL = os.Getenv("BASE_URL")

	if err := uploadExample1(filePath); err != nil {
		fmt.Println("Error in uploadExample1:", err)
	}
	if err := uploadExample2(filePath); err != nil {
		fmt.Println("Error in uploadExample2:", err)
	}
}
