package main

import (
	"bytes"
	"encoding/json"
	"fmt"
	"io"
	"log"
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

// Function to check job status and handle results or errors
// Poll for job status until completed or failed
func waitForJobByPolling(jobID string) (*Job, error) {
	for i := 0; i < 10; i++ {
		time.Sleep(2 * time.Second)
		job, err := getJobStatus(jobID)
		if err != nil {
			return nil, err
		}
		if job.Status == "completed" || job.Status == "failed" {
			return job, nil
		}
	}
	return nil, fmt.Errorf("Poll timeout")
}

// Function to get job status from FreeConvert API
func getJobStatus(jobID string) (*Job, error) {
	resp, err := freeconvertRequest("GET", "/process/jobs/"+jobID, nil)
	if err != nil {
		return nil, err
	}
	defer resp.Body.Close()

	var job Job
	if err := json.NewDecoder(resp.Body).Decode(&job); err != nil {
		return nil, err
	}
	return &job, nil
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

	// Create a job with a deliberate error (input_format: mp4 for an SVG file)
	tasks := map[string]interface{}{
		"myImport1": map[string]interface{}{
			"operation": "import/url",
			"url":       "https://cdn.freeconvert.com/logo_theme.svg",
			"filename":  "logo.svg",
		},
		"myConvert1": map[string]interface{}{
			"operation": "convert",
			"input":     "myImport1",
			// Deliberately treat the input file as 'mp4' to cause a failure. (the input file is actually a 'svg' image)
			"input_format":  "mp4",
			"output_format": "mp3",
		},
		"myExport1": map[string]interface{}{
			"operation": "export/url",
			"input":     "myConvert1",
		},
	}

	createdJob, err := createJob(tasks)
	if err != nil {
		fmt.Println("Error creating job:", err)
		return
	}
	jobID := createdJob.ID
	fmt.Println("Created job", jobID)

	job, err := waitForJobByPolling(jobID)
	if err != nil {
		log.Fatalf("Error polling job: %v", err)
	}

	// Print any success or failure results:
	if job.Status == "completed" {
		fmt.Println("Job completed.")
	} else {
		if job.Result != nil {
			fmt.Printf("Job failed. [%s] - %s\n", job.Result.ErrorCode, job.Result.Msg)
		} else {
			fmt.Println("Job failed.")
		}
	}

	for _, t := range job.Tasks {
		if t.Status == "completed" {
			if t.Result != nil && t.Result.URL != "" {
				fmt.Printf("Task %s completed. result.url: %s\n", t.Name, t.Result.URL)
			} else {
				fmt.Printf("Task %s completed.\n", t.Name)
			}
		} else {
			if t.Result != nil && t.Result.ErrorCode != "" && t.Result.Msg != "" {
				fmt.Printf("Task %s failed. [%s] - %s\n", t.Name, t.Result.ErrorCode, t.Result.Msg)
			} else {
				fmt.Printf("Task %s failed.\n", t.Name)
			}
		}
	}
}
