using System;
using System.Text.RegularExpressions;
using System.Linq;
using Tesseract;
using UglyToad.PdfPig;

public class AadhaarData
{
    public string? Name { get; set; }
    public string? DOB { get; set; }
    public string? AadhaarNo { get; set; }
    public string? Gender { get; set; }
}

public class PANData
{
    public string? Name { get; set; }
    public string? DOB { get; set; }
    public string? PANNo { get; set; }
}

public class ECData
{
    public string? ApplicationNumber { get; set; }
    public string? ApplicantName { get; set; }
    public string? ApplicantAddress { get; set; }
    public string? SurveyNo { get; set; }
    public string? MeasuringArea { get; set; }
    public string? Village { get; set; }
    public string? Hobli { get; set; }
    public string? Taluk { get; set; }
    public string? District { get; set; }
    public string? PropertyType { get; set; }
    public string? UnitNumber { get; set; }
    public string? ProjectName { get; set; }
    public string? DimensionEW { get; set; }
    public string? DimensionNS { get; set; }
}

class DocumentExtractor
{
    static void Main(string[] args)
    {
        var tessDataPath = @"C:\Users\Siddlingreddy\source\repos\OCRDemo\OCRDemo\tessdata";

        // Updated file paths based on your pinned documents
        string aadhaarPath = @"C:\Users\Siddlingreddy\Downloads\IMAGES\ChatGPT Image Sep 22, 2025, 09_59_50 PM.png";
        string panPath = @"C:\Users\Siddlingreddy\Downloads\IMAGES\ChatGPT Image Sep 22, 2025, 09_59_52 PM.png";
        string ecPath = @"path\to\Application_Form_No_22_Whitefield.pdf";

        // Extract Aadhaar documents
        Console.WriteLine("\n========== AADHAAR 1 ==========");
        AadhaarData aadhaar1 = ExtractAadhaar(aadhaarPath, tessDataPath);
        PrintAadhaarData(aadhaar1);

        Console.WriteLine("\n========== AADHAAR 2 ==========");
        AadhaarData aadhaar2 = ExtractAadhaar(panPath, tessDataPath);
        PrintAadhaarData(aadhaar2);

        // Extract EC Document
        Console.WriteLine("\n========== ENCUMBRANCE CERTIFICATE ==========");
        ECData ec = ExtractECData(ecPath);
        PrintECData(ec);
    }

    static AadhaarData ExtractAadhaar(string filePath, string tessDataPath)
    {
        using (var ocr = new TesseractEngine(tessDataPath, "eng", EngineMode.Default))
        using (var img = Pix.LoadFromFile(filePath))
        using (var page = ocr.Process(img))
        {
            string text = page.GetText();
            Console.WriteLine("Raw OCR Text:\n" + text);

            var lines = text.Split('\n')
                        .Select(l => l.Trim())
                        .Where(l => !string.IsNullOrWhiteSpace(l) &&
                                   !l.Contains("SAMPLE") &&
                                   !l.Contains("DEMO") &&
                                   !l.Contains("PROJECT") &&
                                   !l.Contains("Sample country") &&
                                   !l.Contains("USE ONLY"))
                        .ToList();

            AadhaarData data = new AadhaarData();

            // Extract Aadhaar number (12 digits)
            data.AadhaarNo = lines.FirstOrDefault(l => Regex.IsMatch(l, @"^\d{12}$")) ??
                           lines.FirstOrDefault(l => Regex.IsMatch(l, @"\b\d{12}\b"));

            // Extract Date of Birth
            data.DOB = lines.FirstOrDefault(l => Regex.IsMatch(l, @"\b\d{1,2}/\d{1,2}/\d{4}\b")) ??
                      lines.FirstOrDefault(l => Regex.IsMatch(l, @"Date of Birth[:\s]*(\d{1,2}/\d{1,2}/\d{4})", RegexOptions.IgnoreCase));

            if (data.DOB != null)
            {
                var dobMatch = Regex.Match(data.DOB, @"\b\d{1,2}/\d{1,2}/\d{4}\b");
                if (dobMatch.Success) data.DOB = dobMatch.Value;
            }

            // Extract Gender
            data.Gender = lines.FirstOrDefault(l => l.Equals("Male", StringComparison.OrdinalIgnoreCase) ||
                                                  l.Equals("Female", StringComparison.OrdinalIgnoreCase) ||
                                                  l.Equals("M", StringComparison.OrdinalIgnoreCase) ||
                                                  l.Equals("F", StringComparison.OrdinalIgnoreCase));

            // Extract Name - look for lines that are likely names (not numbers, not dates, not gender)
            foreach (var line in lines)
            {
                if (!Regex.IsMatch(line, @"\d") &&
                    !line.Equals("Male", StringComparison.OrdinalIgnoreCase) &&
                    !line.Equals("Female", StringComparison.OrdinalIgnoreCase) &&
                    !line.Contains("Date of Birth") &&
                    !line.Contains("Aadhaar") &&
                    line.Length > 3 &&
                    data.Name == null)
                {
                    data.Name = line;
                }
            }

            return data;
        }
    }

    static ECData ExtractECData(string filePath)
    {
        string text = "";

        using (var pdf = PdfDocument.Open(filePath))
        {
            foreach (var page in pdf.GetPages())
            {
                text += page.Text + "\n";
            }
        }

        // Clean up the text
        text = Regex.Replace(text, @"\r\n|\n", " ");
        text = Regex.Replace(text, @"\s{2,}", " ");

        Console.WriteLine("PDF Text:\n" + text);

        ECData data = new ECData();

        // Extract using key-value pair pattern
        data.ApplicationNumber = ExtractValue(text, @"ApplicationNumber[:\s]*([A-Z0-9\-]+)");
        data.ApplicantName = ExtractValue(text, @"ApplicantName[:\s]*([A-Z\s]+)");
        data.ApplicantAddress = ExtractValue(text, @"ApplicantAddress[:\s]*([A-Z0-9,\s\-]+)");
        data.SurveyNo = ExtractValue(text, @"SurveyNo[:\s]*([\d/]+)");
        data.MeasuringArea = ExtractValue(text, @"Total Area[:\s]*([\d]+\s*Sqft|Soft)");
        data.Village = ExtractValue(text, @"Village[:\s]*([A-Za-z\s]+)");
        data.Hobli = ExtractValue(text, @"Hobli[:\s]*([A-Za-z\s]+)");
        data.Taluk = ExtractValue(text, @"Taluk[:\s]*([A-Za-z\s]+)");
        data.District = ExtractValue(text, @"District[:\s]*([A-Za-z\s]+)");
        data.PropertyType = ExtractValue(text, @"Property Type[:\s]*([A-Za-z\s]+)");
        data.UnitNumber = ExtractValue(text, @"Flat/Unit Number[:\s]*([A-Z0-9\-,\s]+)");
        data.ProjectName = ExtractValue(text, @"Project Name[:\s]*([A-Za-z\s]+)");
        data.DimensionEW = ExtractValue(text, @"East to West[:\s]*([\d]+\s*feet)");
        data.DimensionNS = ExtractValue(text, @"North to South[:\s]*([\d]+\s*feet)");

        return data;
    }

    static string ExtractValue(string text, string pattern)
    {
        var match = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value.Trim() : null;
    }

    static void PrintAadhaarData(AadhaarData data)
    {
        Console.WriteLine($"Name: {data.Name ?? "Not Found"}");
        Console.WriteLine($"DOB: {data.DOB ?? "Not Found"}");
        Console.WriteLine($"Aadhaar No: {data.AadhaarNo ?? "Not Found"}");
        Console.WriteLine($"Gender: {data.Gender ?? "Not Found"}");
    }

    static void PrintECData(ECData data)
    {
        Console.WriteLine($"Application Number: {data.ApplicationNumber ?? "Not Found"}");
        Console.WriteLine($"Applicant Name: {data.ApplicantName ?? "Not Found"}");
        Console.WriteLine($"Applicant Address: {data.ApplicantAddress ?? "Not Found"}");
        Console.WriteLine($"Survey No: {data.SurveyNo ?? "Not Found"}");
        Console.WriteLine($"Measuring Area: {data.MeasuringArea ?? "Not Found"}");
        Console.WriteLine($"Village: {data.Village ?? "Not Found"}");
        Console.WriteLine($"Hobli: {data.Hobli ?? "Not Found"}");
        Console.WriteLine($"Taluk: {data.Taluk ?? "Not Found"}");
        Console.WriteLine($"District: {data.District ?? "Not Found"}");
        Console.WriteLine($"Property Type: {data.PropertyType ?? "Not Found"}");
        Console.WriteLine($"Unit Number: {data.UnitNumber ?? "Not Found"}");
        Console.WriteLine($"Project Name: {data.ProjectName ?? "Not Found"}");
        Console.WriteLine($"East-West Dimension: {data.DimensionEW ?? "Not Found"}");
        Console.WriteLine($"North-South Dimension: {data.DimensionNS ?? "Not Found"}");
    }
}