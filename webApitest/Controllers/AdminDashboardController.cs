using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using webApitest.Data;
using webApitest.Models;
using DocumentVerificationDLL;

namespace webApitest.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AdminDashboardController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<AdminDashboardController> _logger;
        private readonly IDocumentVerificationDLL _documentVerificationDLL;

        public AdminDashboardController(ApplicationDbContext context, ILogger<AdminDashboardController> logger, IDocumentVerificationDLL documentVerificationDLL)
        {
            _context = context;
            _logger = logger;
            _documentVerificationDLL = documentVerificationDLL;
        }

        [HttpPost("extract/{uploadId}")]
        [Authorize]
        public async Task<IActionResult> ExtractDocuments(int uploadId)
        {
            try
            {
                // 1. Get uploaded document record
                var upload = await _context.UserUploadedDocuments
                    .Include(u => u.User)
                    .FirstOrDefaultAsync(u => u.Id == uploadId);

                if (upload == null)
                    return NotFound("No uploaded documents found for this upload ID.");

                // 2. Check if files exist
                if (string.IsNullOrEmpty(upload.ECPath) || string.IsNullOrEmpty(upload.AadhaarPath) || string.IsNullOrEmpty(upload.PANPath))
                    return BadRequest("Some document files are missing from the upload record.");

                if (!System.IO.File.Exists(upload.ECPath) || !System.IO.File.Exists(upload.AadhaarPath) || !System.IO.File.Exists(upload.PANPath))
                    return BadRequest("Document files not found on disk.");

                // 3. Call DLL for extraction
                var ecData = await _documentVerificationDLL.ExtractECAsync(upload.ECPath);
                var aadhaarData = await _documentVerificationDLL.ExtractAadhaarAsync(upload.AadhaarPath);
                var panData = await _documentVerificationDLL.ExtractPANAsync(upload.PANPath);

                // 4. Create ExtractedData record
                var extractedData = new webApitest.Models.ExtractedData
                {
                    UploadId = uploadId,
                    ApplicationNumber = ecData?.ApplicationNumber,
                    ApplicantName = ecData?.Name,
                    ApplicantAddress = ecData?.Address,
                    SurveyNo = ecData?.SurveyNumber,
                    MeasuringArea = ecData?.MeasuringArea,
                    Village = ecData?.Village,
                    Hobli = ecData?.Hobli,
                    Taluk = ecData?.Taluk,
                    District = ecData?.District,
                    AadhaarName = aadhaarData?.Name,
                    AadhaarNo = aadhaarData?.AadhaarNumber,
                    DOB = aadhaarData?.DOB,
                    PANName = panData?.Name,
                    PANNo = panData?.PANNumber,
                    CreatedAt = DateTime.UtcNow
                };

                _context.ExtractedData.Add(extractedData);
                await _context.SaveChangesAsync();

                _logger.LogInformation($"Document extraction completed for upload {uploadId} by admin. ExtractedData ID: {extractedData.Id}");

                return Ok(new
                {
                    message = "Data extracted successfully",
                    extractedId = extractedData.Id,
                    uploadId = uploadId,
                    userInfo = new
                    {
                        userId = upload.UserId,
                        userName = upload.User?.FullName,
                        userEmail = upload.User?.Email
                    },
                    extractedData = new
                    {
                        ApplicationNumber = extractedData.ApplicationNumber,
                        ApplicantName = extractedData.ApplicantName,
                        AadhaarName = extractedData.AadhaarName,
                        AadhaarNo = extractedData.AadhaarNo,
                        PANName = extractedData.PANName,
                        PANNo = extractedData.PANNo,
                        SurveyNo = extractedData.SurveyNo,
                        Village = extractedData.Village,
                        District = extractedData.District
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"Error extracting documents for upload {uploadId}");
                return StatusCode(500, "Internal server error during document extraction");
            }
        }

        [HttpGet("uploaded-documents")]
        [Authorize]
        public async Task<IActionResult> GetUploadedDocuments()
        {
            try
            {
                var uploadedDocs = await _context.UserUploadedDocuments
                    .Include(u => u.User)
                    .Select(u => new
                    {
                        u.Id,
                        u.UserId,
                        UserName = u.User.FullName,
                        UserEmail = u.User.Email,
                        u.ECPath,
                        u.AadhaarPath,
                        u.PANPath,
                        u.CreatedAt,
                        HasExtractedData = _context.ExtractedData.Any(e => e.UploadId == u.Id)
                    })
                    .OrderByDescending(u => u.CreatedAt)
                    .ToListAsync();

                return Ok(uploadedDocs);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving uploaded documents");
                return StatusCode(500, "Internal server error");
            }
        }
    }
}