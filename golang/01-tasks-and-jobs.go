package main

import (
	"bytes"
	"encoding/json"
	"fmt"
	"io"
	"net/http"
	"os"

	"github.com/joho/godotenv"
)

// You can generate FreeConvert API key from your user account dashboard.
// Read more at FreeConvert API reference docs: https://www.freeconvert.com/api/v1/
var apiKey string

// FreeConvert API base URL
var baseURL string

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

// creates a import/url task by sending a request to the FreeConvert API
func createImportUrlTask(reqBody map[string]interface{}) (Task, error) {
	resp, err := freeconvertRequest("POST", "/process/import/url", reqBody)
	if err != nil {
		return Task{}, err
	}
	defer resp.Body.Close()

	var task Task
	if err := json.NewDecoder(resp.Body).Decode(&task); err != nil {
		return Task{}, err
	}

	return task, nil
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

func main() {
	// Load environment variables from .env file
	err := godotenv.Load()
	if err != nil {
		fmt.Println("Error loading .env file:", err)
		return
	}

	apiKey = os.Getenv("API_KEY")
	baseURL = os.Getenv("BASE_URL")

	reqBody := map[string]interface{}{
		"url":      "https://cdn.freeconvert.com/logo_theme.svg",
		"filename": "logo.svg",
	}

	// Create a single task
	task, err := createImportUrlTask(reqBody)
	if err != nil {
		fmt.Println("Error creating task:", err)
		return
	}
	fmt.Println("Created task:", task.ID)

	// Create a job with multiple tasks
	tasks := map[string]interface{}{
		"myImport1": map[string]interface{}{
			"operation": "import/url",
			"url":       "https://cdn.freeconvert.com/logo_theme.svg",
			"filename":  "logo.svg",
		},
		"myConvert1": map[string]interface{}{
			"operation":     "convert",
			"input":         "myImport1",
			"output_format": "jpg",
			"options": map[string]interface{}{
				"background":          "#FFFFFF",
				"image_custom_width":  100,
				"image_custom_height": 100,
			},
		},
		"myExport1": map[string]interface{}{
			"operation": "export/url",
			"input":     "myConvert1",
			"filename":  "my-converted-file.jpg",
		},
	}

	job, err := createJob(tasks)
	if err != nil {
		fmt.Println("Error creating job:", err)
		return
	}
	fmt.Println("Created job:", job.ID)
}
