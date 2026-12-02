using Coravel.Invocable;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using VerifiWorker.Archer;
using VerifiWorker.Models;
using VerifiWorker.Models.Archer;
using VerifiWorker.Models.Processor;
using VerifiWorker.Verifi;

namespace VerifiWorker
{
    public class Processor : IInvocable
    {
        private readonly List<PlantConfig> _plants;
        private readonly ArcherConnector _archerConnector;
        private readonly VerifiConnector _verifiConnector;
        private readonly TicketTracker _ticketTracker;
        private readonly ILogger<Processor> _logger;

        public Processor(IOptions<List<PlantConfig>> plants,
            ArcherConnector archerConnector,
            VerifiConnector verifiConnector,
            ILogger<Processor> logger,
            TicketTracker ticketTracker)
        {
            _plants = plants.Value;
            _archerConnector = archerConnector;
            _verifiConnector = verifiConnector;
            _logger = logger;
            _ticketTracker = ticketTracker;
        }

        public async Task Invoke()
        {
            foreach (var plant in _plants)
            {
                _logger.LogDebug("[{Plant}] Starting processing.", plant.Name);
                try
                {
                    await ProcessPlant(plant);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "[{Plant}] Unhandled error during processing.", plant.Name);
                }
            }
        }

        private async Task ProcessPlant(PlantConfig plant)
        {
            _logger.LogDebug("[{Plant}] Fetching Archer batch records.", plant.Name);
            var results = await _archerConnector.GetLatestResultsAsync(
                plant.Archer.ConnectionString,
                DateTime.Now.AddHours(-2).ToUniversalTime());

            if (results is null || results.Count == 0)
            {
                _logger.LogDebug("[{Plant}] Returned no results from archer query.", plant.Name);
                return;
            }

            _logger.LogDebug("[{Plant}] Found {Count} archer records.", plant.Name, results.Count);

            var tickets = results.Select(x => x.TicketId).Distinct().ToList();

            foreach (var ticket in tickets)
            {
                if (!_ticketTracker.IsHubProcessed(plant.Name, ticket))
                {
                    var ticketResults = results.Where(x => x.TicketId == ticket).ToList();
                    var xml = SerializeXML(ticketResults, plant.Processor);
                    if (await _verifiConnector.SendXMLTicket(xml, plant.Verifi))
                    {
                        _logger.LogInformation("[{Plant}] Ticket: {Ticket} sent to hub api.", plant.Name, ticket);
                        if (!plant.Verifi.IsTestingMode)
                        {
                            _ticketTracker.AddHubTicket(plant.Name, ticket);
                        }
                        else
                        {
                            _logger.LogDebug("[{Plant}] Test mode - skipping database write for ticket: {Ticket}", plant.Name, ticket);
                        }
                    }
                    else
                    {
                        _logger.LogError("[{Plant}] Unable to send ticket: {Ticket} to verifi hub api.", plant.Name, ticket);
                    }
                }
                else
                {
                    _logger.LogDebug("[{Plant}] Skipping - Ticket: {Ticket} Already Processed", plant.Name, ticket);
                }
            }
        }

        public string SerializeXML(List<ArcherResult> ticketData, PlantProcessorOptions options)
        {
            var ticketUrl = "https://portal.verificoncrete.com/api/1.3/xml/ticket";
            var typeUrl = "https://portal.verificoncrete.com/api/1.3/xml/common-types";

            var header = ticketData.FirstOrDefault();
            DispatchTicketData? dispatchTicket = null;
            if (header != null)
            {
                dispatchTicket = ExtractDispatchTicketData(header.DispatchTicket);
            }
            else
            {
                throw new Exception("Can't serialize without a header.");
            }

            XNamespace nameSpace1 = ticketUrl;
            XNamespace nameSpace2 = typeUrl;
            XName name1 = nameSpace1 + "verifi-ticket";

            XElement rootElement = new XElement(name1, new XAttribute("xmlns", ticketUrl),
                new XAttribute(XNamespace.Xmlns + "ns2", typeUrl),
                new XAttribute("ticket-id", header.TicketId),
                new XAttribute("order-id", dispatchTicket.OrderNumber),
                new XAttribute("created", header.EndTimeUTC.ToLocalTime()));

            XElement customerContent = new XElement(nameSpace1 + "customer",
                new XAttribute("source-system-id", dispatchTicket.CustomerNubmer), header.Customer);

            XElement jobContent = new XElement(nameSpace1 + "job",
                new XElement(nameSpace1 + "name", dispatchTicket.Project),
                new XElement(nameSpace1 + "address",
                new XElement(nameSpace2 + "address-line", dispatchTicket.DeliveryAddress1),
                new XElement(nameSpace2 + "address-line", dispatchTicket.DeliveryAddress2),
                new XElement(nameSpace2 + "city", string.Empty),
                new XElement(nameSpace2 + "state", string.Empty),
                new XElement(nameSpace2 + "postal-code", string.Empty)),
                new XElement(nameSpace1 + "volume-per-hour", "0",
                    new XAttribute("units", "m3")),
                new XElement(nameSpace1 + "order-size", dispatchTicket.OrderSize,
                    new XAttribute("units", dispatchTicket.Uom)));

            List<XAttribute> plantAttributes = new List<XAttribute>();

            plantAttributes.Add(new XAttribute("source-system-id", dispatchTicket.PlantNumber));
            if (options.MultiLane)
            {
                plantAttributes.Add(new XAttribute("sequence", header.DestinationId));
            }

            XElement plantContent = new XElement(nameSpace1 + "plant", plantAttributes);

            XElement truckContent = new XElement(nameSpace1 + "truck", dispatchTicket.TruckNumber);

            XElement driverNameContent = new XElement(nameSpace1 + "driver",
                new XAttribute("source-system-id", dispatchTicket.DriverNumber), dispatchTicket.DriverName);

            XElement loadsizeContent = new XElement(nameSpace1 + "load-size",
                new XAttribute("units", _archerConnector.GetArcherValue(header.LoadSize, options.IsMetric).Uom), _archerConnector.GetArcherValue(header.LoadSize, options.IsMetric).Value);

            XElement slumpContent = new XElement(nameSpace1 + "target-slump",
                new XAttribute("units", "mm"), new XElement(nameSpace2 + "ordered", dispatchTicket.TargetSlump));

            XElement batchStartContent = new XElement(nameSpace1 + "batch-start", header.StartTimeUTC.ToLocalTime());

            XElement batchFinishContent = new XElement(nameSpace1 + "batch-finish-time", header.EndTimeUTC.ToLocalTime());

            XElement allowedWaterContent = new XElement(nameSpace1 + "net-allowable-water",
                new XAttribute("units", _archerConnector.GetArcherValue(header.AllowedWater, options.IsMetric).Uom), _archerConnector.GetArcherValue(header.AllowedWater, options.IsMetric).Value);

            XElement materialMainContent = new XElement(nameSpace1 + "materials");
            foreach (var item in ticketData)
            {
                materialMainContent.Add(new XElement(nameSpace1 + "material",
                    new XElement(nameSpace1 + "description", item.DispatchId),
                    new XElement(nameSpace1 + "target-weight", _archerConnector.GetArcherValue(item.Target, options.IsMetric).Value,
                        new XAttribute("units", _archerConnector.GetArcherValue(item.Target, options.IsMetric).Uom)),
                    new XElement(nameSpace1 + "measured-weight", _archerConnector.GetArcherValue(item.Actual).Value,
                        new XAttribute("units", _archerConnector.GetArcherValue(item.Actual, options.IsMetric).Uom)),
                    new XElement(nameSpace1 + "apparent-moisture-percentage", header.Moisture),
                    new XElement(nameSpace1 + "absorption-capacity", item.Absorption),
                    new XElement(nameSpace1 + "specific-gravity", "1")));
            }

            rootElement.Add(customerContent);
            rootElement.Add(jobContent);
            rootElement.Add(plantContent);
            rootElement.Add(truckContent);
            rootElement.Add(driverNameContent);

            if (options.IsRegionalPrefix)
            {
                XElement mixContent = new XElement(nameSpace1 + "mix",
                    new XElement(nameSpace1 + "mix-code", "R" + dispatchTicket.MixCode));
                rootElement.Add(mixContent);
            }
            else
            {
                XElement mixContent = new XElement(nameSpace1 + "mix",
                    new XElement(nameSpace1 + "mix-code", dispatchTicket.MixCode));
                rootElement.Add(mixContent);
            }

            rootElement.Add(loadsizeContent);
            rootElement.Add(slumpContent);
            rootElement.Add(batchStartContent);
            rootElement.Add(batchFinishContent);
            rootElement.Add(allowedWaterContent);
            rootElement.Add(materialMainContent);

            return rootElement.ToString(SaveOptions.DisableFormatting);
        }

        public DispatchTicketData ExtractDispatchTicketData(string dispatchTicket)
        {
            var result = new DispatchTicketData();

            var dispatchTicketData = new List<DispatchTicketItem>();

            var values = dispatchTicket.Split("\t");
            for (int i = 0; i < values.Length; i++)
            {
                var test = values[i].Substring(0, values[i].IndexOf("="));
                var name = values[i].Substring(values[i].IndexOf("=") + 1);
                dispatchTicketData.Add(new DispatchTicketItem
                {
                    Id = int.Parse(values[i].Substring(0, values[i].IndexOf("="))),
                    Value = values[i].Substring(values[i].IndexOf("=") + 1)
                });
            }

            //Mix Code 5
            result.MixCode = ExtractField(5, dispatchTicketData);
            //Ordered Slump 7
            result.TargetSlump = ExtractField(7, dispatchTicketData);
            //Driver Number 14
            result.DriverNumber = ExtractField(14, dispatchTicketData);
            //Driver Name 15
            result.DriverName = ExtractField(15, dispatchTicketData);
            //Delivery Address1 16
            result.DeliveryAddress1 = ExtractField(16, dispatchTicketData);
            //Delivery Address2 17
            result.DeliveryAddress2 = ExtractField(17, dispatchTicketData);
            //Customer Number 181
            result.CustomerNubmer = ExtractField(181, dispatchTicketData);
            //Order Size 28
            result.OrderSize = ExtractField(28, dispatchTicketData);

            result.Uom = ExtractField(31, dispatchTicketData);
            //Truck Number
            result.TruckNumber = ExtractField(3, dispatchTicketData);

            result.Project = ExtractField(188, dispatchTicketData);

            result.OrderNumber = ExtractField(19, dispatchTicketData);

            result.PlantNumber = ExtractField(1, dispatchTicketData);

            return result;
        }

        private string ExtractField(int fieldNumber, List<DispatchTicketItem> Data)
        {
            var search = Data.FirstOrDefault(x => x.Id == fieldNumber);
            if (search == null)
            {
                return string.Empty;
            }

            return search.Value;
        }

    }
}
