using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Threading.Tasks;
using VerifiWorker.Models;

namespace VerifiWorker.Verifi
{
    public class VerifiConnector
    {
        private readonly ILogger<VerifiConnector> _logger;
        private readonly IHttpClientFactory _httpClientFactory;

        public VerifiConnector(ILogger<VerifiConnector> logger, IHttpClientFactory httpClientFactory)
        {
            _logger = logger;
            _httpClientFactory = httpClientFactory;
        }

        public async Task<bool> SendXMLTicket(string xml, PlantVerifiOptions verifiOptions)
        {
            _logger.LogInformation("Sending XML to verifi hub api: {xml}", xml);
            string result = string.Empty;
            if (verifiOptions.IsTestingMode)
                result = "Fake Sent - Testing Mode";

            try
            {
                var httpClient = _httpClientFactory.CreateClient(nameof(VerifiConnector));
                httpClient.DefaultRequestHeaders.Add("verifi-user", verifiOptions.Login);
                httpClient.DefaultRequestHeaders.Add("verifi-user-pass", verifiOptions.Password);
                if (!verifiOptions.IsTestingMode)
                {
                    var response = await httpClient.PostAsync("ticket/v1.0", new StringContent(xml, Encoding.UTF8, "application/xml"));
                    result = await response.Content.ReadAsStringAsync();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError("Error sending ticket to verifi - " + ex.Message);
                _logger.LogError("Ticket XML:");
                _logger.LogError(xml);
                _logger.LogError(result);
                return false;
            }

            _logger.LogDebug("Hub Upload Result: {result}", result);
            if (result.Contains("Saved") || result.Contains("Sent"))
            {
                return true;
            }
            return false;
        }
    }
}
