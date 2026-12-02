using Microsoft.Data.SqlClient;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using VerifiWorker.Models.Archer;

namespace VerifiWorker.Archer
{
    public class ArcherConnector
    {
        private readonly ILogger<ArcherConnector> _logger;

        public ArcherConnector(ILogger<ArcherConnector> logger)
        {
            _logger = logger;
        }

        public async Task<List<ArcherResult>> GetLatestResultsAsync(string connectionString, DateTime greaterThanDateUTC)
        {
            var result = new List<ArcherResult>();
            using (SqlConnection conn = new SqlConnection(connectionString))
            {
                SqlCommand command = new SqlCommand(GetLatestResultsQuery(greaterThanDateUTC), conn);
                try
                {
                    conn.Open();
                    SqlDataReader reader = await command.ExecuteReaderAsync();

                    if (reader.HasRows)
                    {
                        while (reader.Read())
                        {
                            var row = new ArcherResult
                            {
                                LoadKey = reader.GetInt32(0),
                                TicketId = reader.GetString(1),
                                LoadSize = reader.GetString(2),
                                Customer = reader.GetString(3),
                                DispatchId = reader.IsDBNull(4) ? "" : reader.GetString(4),
                                StartTimeUTC = reader.GetDateTime(5),
                                EndTimeUTC = reader.GetDateTime(6),
                                AllowedWater = reader.GetString(7),
                                Actual = reader.GetString(8),
                                Target = reader.GetString(9),
                                Absorption = reader.GetDouble(10),
                                BatchDischargeTime = reader.IsDBNull(11) ? null : reader.GetDateTime(11),
                                DispatchTicket = reader.GetString(12),
                                Moisture = reader.GetDouble(13),
                                DestinationId = reader.GetString(14)
                            };

                            result.Add(row);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogDebug($"Error getting data from SQL. Exception: {ex.Message}");
                }
            }

            return result;
        }

        private string GetLatestResultsQuery(DateTime greaterThanDateUTC)
        {
            return @"
                    SELECT 
                        dbo.Loads.[key],
                        dbo.Loads.TicketId,
                        dbo.Loads.[Size],
                        dbo.Loads.Customer,
                        dbo.Materials.DispatchId,
                        dbo.Loads.StartTime,
                        dbo.loads.EndTime,
                        dbo.loads.AllowedWater,
                        dbo.MaterialRequests.Actual, 
                        dbo.MaterialRequests.Target,
                        dbo.MaterialRequests.Absorption,
                        dbo.Loads.BatchDischargeTime, 
                        dbo.Loads.DispatchTicket,
                        dbo.MaterialRequests.Moisture,
                        dbo.Loads.DestinationId
                    FROM 
                        dbo.Loads 
                    INNER JOIN 
                        dbo.MaterialRequests 
                    ON 
                        ( 
                            dbo.Loads.[Key] = dbo.MaterialRequests.LoadKey) 
                    LEFT JOIN 
                        dbo.Jobs 
                    ON 
                        ( 
                            dbo.Loads.JobKey = dbo.Jobs.[Key]) 
                    LEFT JOIN 
                        dbo.Materials 
                    ON 
                        ( 
                            dbo.MaterialRequests.Materialkey = dbo.Materials.[Key]) 
                    WHERE 
                        dbo.Loads.EndTime >= '" + greaterThanDateUTC.ToString("yyyy-MM-dd HH:mm:ss") + @"' and BatchResultReported = 1
                    Order By dbo.loads.TicketId
                    ";
        }

        public ArcherValue GetArcherValue(string value, bool isMetric = true)
        {
            if (isMetric)
            {
                ArcherValue result = new ArcherValue();
                if (value.Contains(" l") || value.Contains("l"))
                {
                    var amount = value.Substring(0, value.IndexOf("l")).Trim();
                    var unit = value.Substring(value.IndexOf("l"), 1);
                    result.Value = Math.Round(decimal.Parse(amount), 4);
                    result.Uom = unit;
                }

                if (value.Contains("kg"))
                {
                    var amount = value.Substring(0, value.IndexOf("k")).Trim();
                    var unit = value.Substring(value.IndexOf("k"), 2);
                    result.Value = Math.Round(decimal.Parse(amount), 4);
                    result.Uom = unit;
                }

                if (value.Contains("m3"))
                {
                    var amount = value.Substring(0, value.IndexOf("m")).Trim();
                    var unit = value.Substring(value.IndexOf("m"), 2);
                    result.Value = Math.Round(decimal.Parse(amount), 4);
                    result.Uom = unit;
                }

                return result;
            }
            else
            {
                ArcherValue result = new ArcherValue();
                //gal
                if (value.Contains("g"))
                {
                    var amount = value.Substring(0, value.IndexOf("g")).Trim();
                    var unit = value.Substring(value.IndexOf("g"), 3);
                    result.Value = Math.Round(decimal.Parse(amount), 4);
                    result.Uom = unit;
                }

                //in
                if (value.Contains("in"))
                {
                    var amount = value.Substring(0, value.IndexOf("i")).Trim();
                    var unit = value.Substring(value.IndexOf("i"), 2);
                    result.Value = Math.Round(decimal.Parse(amount), 4);
                    result.Uom = unit;
                }

                //lb
                if (value.Contains("lb"))
                {
                    var amount = value.Substring(0, value.IndexOf("l")).Trim();
                    var unit = value.Substring(value.IndexOf("l"), 2);
                    result.Value = Math.Round(decimal.Parse(amount), 4);
                    result.Uom = unit;
                }

                //y3
                if (value.Contains("y3"))
                {
                    var amount = value.Substring(0, value.IndexOf("y")).Trim();
                    var unit = value.Substring(value.IndexOf("y"), 2);
                    result.Value = Math.Round(decimal.Parse(amount), 4);
                    result.Uom = unit;
                }

                return result;
            }
        }
    }
}
