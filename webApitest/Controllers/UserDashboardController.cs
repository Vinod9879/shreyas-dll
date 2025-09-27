using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using webApitest.Data;
using webApitest.Models;
using System.Security.Claims;
using DocumentVerificationDLL;

namespace webApitest.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class UserDashboardController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<UserDashboardController> _logger;
        private readonly IDocumentVerificationDLL _documentVerificationDLL;

        public UserDashboardController(ApplicationDbContext context, ILogger<UserDashboardController> logger, IDocumentVerificationDLL documentVerificationDLL)
        {
            _context = context;
            _logger = logger;
            _documentVerificationDLL = documentVerificationDLL;
        }

        // Get current user ID from JWT token
        private int GetCurrentUserId()
        {
            var userIdClaim = User.FindFirst("userId")?.Value;
            if (int.TryParse(userIdClaim, out int userId))
                return userId;
            throw new UnauthorizedAccessException("Invalid user token");
        }

        [HttpPost("upload-documents")]
        [Authorize]
        public async Task<ActionResult> UploadDocuments([FromForm] DocumentUploadDto uploadDto)
        {
            try
            {
                var userId = GetCurrentUserId();
                
                // Validate files
                if (uploadDto.EC == null || uploadDto.Aadhaar == null || uploadDto.PAN == null)
                    return BadRequest("All three documents (EC, Aadhaar, PAN) are required");

                // Validate EC document (PDF only)
                if (!IsValidPDF(uploadDto.EC))
                    return BadRequest("EC document must be a PDF file (max 10MB)");

                // Validate Aadhaar document (PNG only)
                if (!IsValidPNG(uploadDto.Aadhaar))
                    return BadRequest("Aadhaar document must be a PNG file (max 10MB)");

                // Validate PAN document (PNG only)
                if (!IsValidPNG(uploadDto.PAN))
                    return BadRequest("PAN document must be a PNG file (max 10MB)");

                // Create uploads directory if not exists
                var uploadsPath = Path.Combine(Directory.GetCurrentDirectory(), "Uploads", "UserDocuments", userId.ToString());
                Directory.CreateDirectory(uploadsPath);

                // Save files with timestamp
                var timestamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
                var ecPath = Path.Combine(uploadsPath, $"EC_{timestamp}.pdf");
                var aadhaarPath = Path.Combine(uploadsPath, $"Aadhaar_{timestamp}.png");
                var panPath = Path.Combine(uploadsPath, $"PAN_{timestamp}.png");

                using (var stream = new FileStream(ecPath, FileMode.Create))
                    await uploadDto.EC.CopyToAsync(stream);

                using (var stream = new FileStream(aadhaarPath, FileMode.Create))
                    await uploadDto.Aadhaar.CopyToAsync(stream);

                using (var stream = new FileStream(panPath, FileMode.Create))
                    await uploadDto.PAN.CopyToAsync(stream);

                // Create UserUploadedDocuments record
                var uploadedDoc = new UserUploadedDocuments
                {
                    UserId = userId,
                    ECPath = ecPath,
                    AadhaarPath = aadhaarPath,
                    PANPath = panPath,
                    CreatedAt = DateTime.UtcNow
                };

                _context.UserUploadedDocuments.Add(uploadedDoc);
                await _context.SaveChangesAsync();

                _logger.LogInformation($"Documents uploaded successfully for user {userId}. Files saved to: EC={ecPath}, Aadhaar={aadhaarPath}, PAN={panPath}");

                return Ok(new { 
                    message = "Documents uploaded successfully",
                    uploadId = uploadedDoc.Id,
                    files = new {
                        EC = Path.GetFileName(ecPath),
                        Aadhaar = Path.GetFileName(aadhaarPath),
                        PAN = Path.GetFileName(panPath)
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error uploading documents");
                return StatusCode(500, "Internal server error");
            }
        }

        // Validate PDF file
        private bool IsValidPDF(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return false;

            // Check file size (10MB limit)
            if (file.Length > 10 * 1024 * 1024)
                return false;

            // Check file extension
            var extension = Path.GetExtension(file.FileName).ToLower();
            if (extension != ".pdf")
                return false;

            // Check MIME type
            if (file.ContentType != "application/pdf")
                return false;

            return true;
        }

        // Validate PNG file
        private bool IsValidPNG(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return false;

            // Check file size (10MB limit)
            if (file.Length > 10 * 1024 * 1024)
                return false;

            // Check file extension
            var extension = Path.GetExtension(file.FileName).ToLower();
            if (extension != ".png")
                return false;

            // Check MIME type
            if (file.ContentType != "image/png")
                return false;

            return true;
        }

        [HttpPost("extract/{uploadId}")]
        [Authorize]
        public async Task<ActionResult> ExtractDocuments(int uploadId)
        {
            try
            {
                var userId = GetCurrentUserId();

                // 1. Get uploaded document record for current user
                var upload = await _context.UserUploadedDocuments
                    .FirstOrDefaultAsync(u => u.Id == uploadId && u.UserId == userId);

                if (upload == null)
                    return NotFound("No uploaded documents found for this upload ID or access denied.");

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

                _logger.LogInformation($"Document extraction completed for upload {uploadId} by user {userId}. ExtractedData ID: {extractedData.Id}");

                return Ok(new
                {
                    message = "Data extracted successfully",
                    extractedId = extractedData.Id,
                    uploadId = uploadId,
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
    }

    // DTO for document upload
    public class DocumentUploadDto
    {
        public IFormFile EC { get; set; } = null!;
        public IFormFile Aadhaar { get; set; } = null!;
        public IFormFile PAN { get; set; } = null!;
    }
}