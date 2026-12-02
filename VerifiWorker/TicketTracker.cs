using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace VerifiWorker
{
    public class TicketTracker
    {
        private readonly ILogger<TicketTracker> _logger;
        private readonly string _connectionString;

        public TicketTracker(ILogger<TicketTracker> logger)
        {
            _logger = logger;
            var dbPath = Path.Combine(AppContext.BaseDirectory, "ticket-tracker.db");
            _connectionString = $"Data Source={dbPath}";
            InitializeDatabase();
        }

        public void AddHubTicket(string plantName, string ticket)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                INSERT OR IGNORE INTO ProcessedTickets (PlantName, TicketNumber, ProcessedAt)
                VALUES (@PlantName, @TicketNumber, @ProcessedAt)
                """;
            cmd.Parameters.AddWithValue("@PlantName", plantName);
            cmd.Parameters.AddWithValue("@TicketNumber", ticket);
            cmd.Parameters.AddWithValue("@ProcessedAt", DateTimeOffset.Now.ToString("o"));
            cmd.ExecuteNonQuery();

            _logger.LogDebug("[{Plant}] Recorded ticket {Ticket} as processed.", plantName, ticket);
        }

        public bool IsHubProcessed(string plantName, string ticket)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                SELECT COUNT(1) FROM ProcessedTickets
                WHERE PlantName = @PlantName AND TicketNumber = @TicketNumber
                """;
            cmd.Parameters.AddWithValue("@PlantName", plantName);
            cmd.Parameters.AddWithValue("@TicketNumber", ticket);

            var count = Convert.ToInt64(cmd.ExecuteScalar());
            if (count > 0)
            {
                _logger.LogDebug("[{Plant}] Ticket {Ticket} already processed.", plantName, ticket);
                return true;
            }

            return false;
        }

        private void InitializeDatabase()
        {
            try
            {
                using var connection = new SqliteConnection(_connectionString);
                connection.Open();

                using var cmd = connection.CreateCommand();
                cmd.CommandText = """
                    CREATE TABLE IF NOT EXISTS ProcessedTickets (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        PlantName TEXT NOT NULL,
                        TicketNumber TEXT NOT NULL,
                        ProcessedAt TEXT NOT NULL,
                        UNIQUE(PlantName, TicketNumber)
                    )
                    """;
                cmd.ExecuteNonQuery();

                _logger.LogInformation("Ticket tracker database initialized at {Path}",
                    _connectionString.Replace("Data Source=", ""));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to initialize ticket tracker database.");
            }
        }
    }
}
