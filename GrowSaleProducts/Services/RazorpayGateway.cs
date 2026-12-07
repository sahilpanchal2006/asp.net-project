using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GrowSaleProducts.Services;

// The only code that talks to Razorpay. The keys come from configuration (User Secrets on this
// computer), never from a file in the project. Without keys the site simply takes no online payments.
public class RazorpayGateway(HttpClient http, IConfiguration configuration)
{
    private readonly string baseUrl = (configuration["Razorpay:BaseUrl"] ?? "https://api.razorpay.com").TrimEnd('/');
    private string Secret => configuration["Razorpay:KeySecret"] ?? "";

    public string KeyId => configuration["Razorpay:KeyId"] ?? "";
    public bool IsConfigured => !string.IsNullOrWhiteSpace(KeyId) && !string.IsNullOrWhiteSpace(Secret);

    // A new Razorpay order is needed for every attempt to pay.
    public async Task<string> CreateOrderAsync(long paise, string receipt)
    {
        using var request = Request(HttpMethod.Post, "/v1/orders");
        request.Content = new StringContent(JsonSerializer.Serialize(new { amount = paise, currency = "INR", receipt }), Encoding.UTF8, "application/json");
        using var response = await http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetString() ?? throw new JsonException("Razorpay returned no order id.");
    }

    // Asks Razorpay directly, so a payment counts only once Razorpay itself says the money was taken.
    public async Task<(string PaymentId, long Paise)?> GetCapturedPaymentAsync(string orderId)
    {
        using var request = Request(HttpMethod.Get, $"/v1/orders/{Uri.EscapeDataString(orderId)}/payments");
        using var response = await http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        foreach (var item in json.RootElement.GetProperty("items").EnumerateArray())
        {
            if (item.GetProperty("status").GetString() == "captured")
                return (item.GetProperty("id").GetString() ?? "", item.GetProperty("amount").GetInt64());
        }
        return null;
    }

    // Uses the order id saved on our side, as Razorpay requires, and not the one sent by the browser.
    public bool IsValidSignature(string orderId, string paymentId, string signature)
    {
        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes($"{orderId}|{paymentId}"));
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(Convert.ToHexString(expected).ToLowerInvariant()), Encoding.UTF8.GetBytes(signature));
    }

    private HttpRequestMessage Request(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, baseUrl + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{KeyId}:{Secret}")));
        return request;
    }
}
