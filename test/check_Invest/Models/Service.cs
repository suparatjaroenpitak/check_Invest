using CsvHelper;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Concurrent; // For ConcurrentBag
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web.Mvc; // Assuming this is an ASP.NET MVC Controller
using check_Invest.Models;
using check_Invest.Services;

namespace check_Invest.Services
{
    public class StockService
    {
        private readonly string _csvPath;

        public StockService(string csvPath = null)
        {
            // In a real ASP.NET application, you would typically use IWebHostEnvironment
            // or IHostingEnvironment to get the Content Root Path.
            // For this example, we'll use a placeholder or allow it to be passed.
            _csvPath = csvPath ?? GetDefaultCsvPath();
        }

        // Helper method to get the default CSV path for demonstration if not specified.
        private string GetDefaultCsvPath()
        {
            // This is a simpler method for demonstration.
            // In a real application, consider using IWebHostEnvironment.ContentRootPath
            // or AppDomain.CurrentDomain.BaseDirectory for console/desktop apps.
            // For this example, we'll use a relative path that might work in some contexts.
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            string appDataPath = Path.Combine(baseDirectory, "App_Data");
            if (!Directory.Exists(appDataPath))
            {
                Directory.CreateDirectory(appDataPath);
            }
            return Path.Combine(appDataPath, "stocks.csv");
        }

        public List<Stock> LoadStocks()
        {
            // Check if the CSV file exists.
            if (!File.Exists(_csvPath))
            {
                Console.WriteLine($"Error: CSV file not found at {_csvPath}");
                return new List<Stock>(); // Return an empty list if file not found.
            }

            try
            {
                using (var reader = new StreamReader(_csvPath))
                using (var csv = new CsvReader(reader, CultureInfo.InvariantCulture))
                {
                    // Read data from CSV and convert to CsvModel.
                    var records = csv.GetRecords<CsvModel>().ToList();

                    // Convert CsvModel to Stock objects.
                    return records.Select(r => new Stock
                    {
                        Symbol = r.Symbol,
                        Name = r.Name,
                    }).ToList();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading stocks from CSV: {ex.Message}");
                return new List<Stock>();
            }
        }

        // Internal class for mapping CSV data.
        private class CsvModel { public string Symbol { get; set; } public string Name { get; set; } }
        public async Task<(decimal currentPrice, decimal ema, decimal rsi, long volume, List<decimal> allClosePrices, List<decimal> allHighPrices, List<decimal> allLowPrices, List<decimal> allOpenPrices, List<long> timestamps)> GetPriceAndEMAAndRSIAndVolume(
            string symbol,
            int emaPeriod = 20,
            int rsiPeriod = 14,
            bool useProvidedData = false,
            decimal providedCurrentPrice = 0m,
            decimal providedEma = 0m,
            decimal providedRsi = 0m,
            long providedVolume = 0L,
            List<decimal> providedAllClosePrices = null,
            List<decimal> providedAllHighPrices = null,
            List<decimal> providedAllLowPrices = null,
            List<decimal> providedAllOpenPrices = null,
            List<long> providedTimestamps = null)
        {
            // If set to use provided data, return those directly.
            if (useProvidedData)
            {
                return (providedCurrentPrice, providedEma, providedRsi, providedVolume, providedAllClosePrices, providedAllHighPrices, providedAllLowPrices, providedAllOpenPrices, providedTimestamps);
            }

            // URL to fetch chart data from Yahoo Finance API.
            // interval=1d (daily) and range=1y (1 year) to ensure sufficient and detailed historical data for accurate technical indicator calculations (e.g., EMA, RSI, Fibonacci).
            var url = $"https://query1.finance.yahoo.com/v8/finance/chart/{symbol}?interval=1d&range=1y";

            // HttpClient should be managed appropriately in a real application (e.g., using HttpClientFactory).
            // But for this example, 'using' is sufficient.
            using (var client = new HttpClient())
            {
                // Add User-Agent to avoid being blocked.
                client.DefaultRequestHeaders.Add("User-Agent", "C# Stock Analyzer App");

                int retryCount = 3; // Number of retries.
                while (retryCount > 0)
                {
                    try
                    {
                        HttpResponseMessage response = await client.GetAsync(url);

                        if (response.IsSuccessStatusCode)
                        {
                            String res = await response.Content.ReadAsStringAsync();
                            JObject json = JObject.Parse(res);

                            // Extract timestamp, open, close, high, low prices, and volume.
                            List<long> timestamps = json["chart"]?["result"]?[0]?["timestamp"]?.Values<long>().ToList();
                            List<decimal?> opens = json["chart"]?["result"]?[0]?["indicators"]?["quote"]?[0]?["open"]?.Values<decimal?>().ToList();
                            var closes = json["chart"]?["result"]?[0]?["indicators"]?["quote"]?[0]?["close"]?.Values<decimal?>().ToList();
                            var highs = json["chart"]?["result"]?[0]?["indicators"]?["quote"]?[0]?["high"]?.Values<decimal?>().ToList();
                            var lows = json["chart"]?["result"]?[0]?["indicators"]?["quote"]?[0]?["low"]?.Values<decimal?>().ToList();
                            var volumes = json["chart"]?["result"]?[0]?["indicators"]?["quote"]?[0]?["volume"]?.Values<long?>().ToList();

                            // Check if fetched data is null or empty.
                            if (timestamps == null || opens == null || closes == null || highs == null || lows == null || volumes == null ||
                                !timestamps.Any() || !opens.Any() || !closes.Any() || !highs.Any() || !lows.Any() || !volumes.Any())
                            {
                                Console.WriteLine($"Missing essential data for {symbol} or incomplete data.");
                                return (0, 0, 0, 0, new List<decimal>(), new List<decimal>(), new List<decimal>(), new List<decimal>(), new List<long>());
                            }

                            // Filter out null values from open, close, high, low prices, and volume.
                            var validOpenPrices = opens.Where(o => o.HasValue).Select(o => o.Value).ToList();
                            var validClosePrices = closes.Where(c => c.HasValue).Select(c => c.Value).ToList();
                            var validHighPrices = highs.Where(h => h.HasValue).Select(h => h.Value).ToList();
                            var validLowPrices = lows.Where(l => l.HasValue).Select(l => l.Value).ToList();
                            var validTradeVolumes = volumes.Where(v => v.HasValue).Select(v => v.Value).ToList();

                            // Check if there is enough price data (counts must be equal).
                            if (validClosePrices.Count == 0 || validOpenPrices.Count != validClosePrices.Count ||
                                validHighPrices.Count != validClosePrices.Count || validLowPrices.Count != validClosePrices.Count ||
                                validTradeVolumes.Count != validClosePrices.Count || timestamps.Count != validClosePrices.Count)
                            {
                                Console.WriteLine($"Price/Volume/Timestamp data inconsistent for {symbol}.");
                                return (0, 0, 0, 0, new List<decimal>(), new List<decimal>(), new List<decimal>(), new List<decimal>(), new List<long>());
                            }

                            decimal currentPrice = validClosePrices.Last(); // Latest close price.
                            long currentVolume = validTradeVolumes.LastOrDefault(); // Latest volume.

                            // Check if there is enough data for EMA and RSI calculation.
                            if (validClosePrices.Count < Math.Max(emaPeriod, rsiPeriod))
                            {
                                Console.WriteLine($"Insufficient data for EMA/RSI calculation for {symbol}. Need {Math.Max(emaPeriod, rsiPeriod)} days but only have {validClosePrices.Count} days.");
                                return (currentPrice, 0, 0, currentVolume, validClosePrices, validHighPrices, validLowPrices, validOpenPrices, timestamps); // Return existing current price and volume.
                            }

                            decimal ema = CalculateEMA(validClosePrices, emaPeriod);
                            decimal rsi = CalculateRSI(validClosePrices, rsiPeriod);

                            return (currentPrice, ema, rsi, currentVolume, validClosePrices, validHighPrices, validLowPrices, validOpenPrices, timestamps);
                        }
                        else if ((int)response.StatusCode == 429) // Too Many Requests
                        {
                            Console.WriteLine($"Rate Limit hit for {symbol}. Waiting and retrying...");
                            await Task.Delay(1000); // Wait 1 second and retry.
                            retryCount--;
                        }
                        else
                        {
                            Console.WriteLine($"Error fetching data for {symbol}: Status {response.StatusCode} - {await response.Content.ReadAsStringAsync()}");
                            return (0, 0, 0, 0, new List<decimal>(), new List<decimal>(), new List<decimal>(), new List<decimal>(), new List<long>());
                        }
                    }
                    catch (HttpRequestException httpEx)
                    {
                        Console.WriteLine($"Network connection error for {symbol}: {httpEx.Message}");
                        await Task.Delay(1000); // Wait 1 second and retry.
                        retryCount--;
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Unexpected error fetching data for {symbol}: {ex.Message}");
                        return (0, 0, 0, 0, new List<decimal>(), new List<decimal>(), new List<decimal>(), new List<decimal>(), new List<long>());
                    }
                }
                Console.WriteLine($"Could not fetch data for {symbol} after multiple retries.");



                return (0, 0, 0, 0, new List<decimal>(), new List<decimal>(), new List<decimal>(), new List<decimal>(), new List<long>()); // Return 0 if still rate limited or other errors after retries.
            }
        }

        private decimal CalculateSMA(List<decimal> prices, int period)
        {
            if (prices == null || prices.Count < period)
                return 0;
            // Use the latest 'period' days data.
            return Math.Round(prices.Skip(prices.Count - period).Take(period).Average(), 2);
        }

        private decimal CalculateEMA(List<decimal> prices, int period)
        {
            if (prices == null || prices.Count < period)
                return 0;

            // Multiplier for EMA.
            decimal multiplier = 2m / (period + 1);

            // Calculate Simple Moving Average (SMA) for the first EMA.
            decimal ema = prices.Take(period).Average();

            // Calculate EMA for the remaining prices.
            for (int i = period; i < prices.Count; i++)
            {
                ema = ((prices[i] - ema) * multiplier) + ema;
            }
            return Math.Round(ema, 2); // Round to 2 decimal places.
        }

        private decimal CalculateRSI(List<decimal> prices, int period)
        {
            if (prices == null || prices.Count <= period)
                return 0;

            List<decimal> gains = new List<decimal>();
            List<decimal> losses = new List<decimal>();

            // Calculate price changes, gains, and losses.
            for (int i = 1; i < prices.Count; i++)
            {
                decimal change = prices[i] - prices[i - 1];
                if (change > 0)
                {
                    gains.Add(change);
                    losses.Add(0);
                }
                else
                {
                    gains.Add(0);
                    losses.Add(Math.Abs(change));
                }
            }

            if (gains.Count < period) return 0;
            decimal avgGain = gains.Take(period).Average();
            decimal avgLoss = losses.Take(period).Average();

            for (int i = period; i < gains.Count; i++)
            {
                avgGain = ((avgGain * (period - 1)) + gains[i]) / period;
                avgLoss = ((avgLoss * (period - 1)) + losses[i]) / period;
            }

            // Avoid division by zero.
            if (avgLoss == 0) return 100; // If no losses, RSI is 100.
            if (avgGain == 0) return 0;    // If no gains, RSI is 0.

            decimal rs = avgGain / avgLoss;
            return Math.Round(100 - (100 / (1 + rs)), 2); // Round to 2 decimal places.
        }

        //private decimal CalculateATR(List<decimal> highs, List<decimal> lows, List<decimal> closes, int period)
        //{
        //    if (highs == null || lows == null || closes == null || highs.Count < period || lows.Count < period || closes.Count < period)
        //        return 0;

        //    List<decimal> trueRanges = new List<decimal>();
        //    // True Range for the first day (using High - Low).
        //    trueRanges.Add(highs[0] - lows[0]);

        //    // True Range for subsequent days (max(High-Low, abs(High-PrevClose), abs(Low-PrevClose))).
        //    for (int i = 1; i < closes.Count; i++)
        //    {
        //        decimal tr1 = highs[i] - lows[i];
        //        decimal tr2 = Math.Abs(highs[i] - closes[i - 1]);
        //        decimal tr3 = Math.Abs(lows[i] - closes[i - 1]);
        //        trueRanges.Add(Math.Max(tr1, Math.Max(tr2, tr3)));
        //    }

        //    if (trueRanges.Count < period) return 0;

        //    // Initial ATR is SMA of first 'period' True Ranges.
        //    decimal atr = trueRanges.Take(period).Average();

        //    // Subsequent ATRs are smoothed.
        //    for (int i = period; i < trueRanges.Count; i++)
        //    {
        //        atr = ((atr * (period - 1)) + trueRanges[i]) / period;
        //    }
        //    return Math.Round(atr, 2);
        //}
        private decimal CalculateStandardDeviation(List<decimal> prices, int period)
        {
            if (prices == null || prices.Count < period)
                return 0;

            List<decimal> relevantPrices = prices.Skip(prices.Count - period).Take(period).ToList();
            decimal mean = relevantPrices.Average();
            decimal sumOfSquaresOfDifferences = relevantPrices.Sum(p => (p - mean) * (p - mean));
            return (decimal)Math.Sqrt((double)(sumOfSquaresOfDifferences / period));
        }

        private (decimal upper, decimal middle, decimal lower) CalculateBollingerBands(List<decimal> prices, int period = 20, decimal numStdDev = 2)
        {
            if (prices == null || prices.Count < period)
                return (0, 0, 0);

            decimal middleBand = CalculateSMA(prices, period);
            decimal stdDev = CalculateStandardDeviation(prices, period);

            decimal upperBand = Math.Round(middleBand + (stdDev * numStdDev), 2);
            decimal lowerBand = Math.Round(middleBand - (stdDev * numStdDev), 2);

            return (upperBand, middleBand, lowerBand);
        }

        private (decimal macdLine, decimal signalLine) CalculateMACD(List<decimal> prices, int fastPeriod = 12, int slowPeriod = 26, int signalPeriod = 9)
        {
            if (prices == null || prices.Count < Math.Max(slowPeriod, fastPeriod) + signalPeriod)
                return (0, 0);

            List<decimal> fastEMA = new List<decimal>();
            List<decimal> slowEMA = new List<decimal>();
            List<decimal> macdLineValues = new List<decimal>();

            // Calculate Fast EMA
            decimal emaFast = prices.Take(fastPeriod).Average();
            fastEMA.Add(emaFast);
            for (int i = fastPeriod; i < prices.Count; i++)
            {
                emaFast = ((prices[i] - emaFast) * (2m / (fastPeriod + 1))) + emaFast;
                fastEMA.Add(emaFast);
            }

            // Calculate Slow EMA
            decimal emaSlow = prices.Take(slowPeriod).Average();
            slowEMA.Add(emaSlow);
            for (int i = slowPeriod; i < prices.Count; i++)
            {
                emaSlow = ((prices[i] - emaSlow) * (2m / (slowPeriod + 1))) + emaSlow;
                slowEMA.Add(emaSlow);
            }

            // Adjust lengths to match for MACD Line calculation
            int minLength = Math.Min(fastEMA.Count, slowEMA.Count);
            for (int i = 0; i < minLength; i++)
            {
                macdLineValues.Add(fastEMA[fastEMA.Count - minLength + i] - slowEMA[slowEMA.Count - minLength + i]);
            }

            if (macdLineValues.Count < signalPeriod)
                return (macdLineValues.Any() ? macdLineValues.Last() : 0, 0); // Return MACD Line if available, else 0

            // Calculate Signal Line (EMA of MACD Line)
            decimal signalLine = macdLineValues.Take(signalPeriod).Average();
            for (int i = signalPeriod; i < macdLineValues.Count; i++)
            {
                signalLine = ((macdLineValues[i] - signalLine) * (2m / (signalPeriod + 1))) + signalLine;
            }

            return (Math.Round(macdLineValues.Last(), 2), Math.Round(signalLine, 2));
        }

        private (decimal k, decimal d) CalculateStochasticOscillator(List<decimal> highs, List<decimal> lows, List<decimal> closes, int kPeriod = 14, int dPeriod = 3)
        {
            if (highs == null || lows == null || closes == null || closes.Count < kPeriod)
                return (0, 0);

            List<decimal> kValues = new List<decimal>();

            for (int i = kPeriod - 1; i < closes.Count; i++)
            {
                decimal highestHigh = highs.Skip(i - kPeriod + 1).Take(kPeriod).Max();
                decimal lowestLow = lows.Skip(i - kPeriod + 1).Take(kPeriod).Min();

                if (highestHigh == lowestLow)
                {
                    kValues.Add(0); // Or handle this case as desired.
                }
                else
                {
                    decimal k = ((closes[i] - lowestLow) / (highestHigh - lowestLow)) * 100m;
                    kValues.Add(k);
                }
            }

            if (kValues.Count < dPeriod)
                return (kValues.Any() ? Math.Round(kValues.Last(), 2) : 0, 0);

            decimal dValue = CalculateSMA(kValues, dPeriod); // %D is SMA of %K.

            return (Math.Round(kValues.Last(), 2), Math.Round(dValue, 2));
        }

        //private decimal GetHighestValue(List<decimal> prices, int period)
        //{
        //    if (prices == null || prices.Count < period)
        //        return 0;
        //    // Use the latest 'period' days data.
        //    return prices.Skip(prices.Count - period).Take(period).Max();
        //}

        private (decimal fib23_6, decimal fib38_2, decimal fib50, decimal fib61_8, decimal fib78_6, decimal fib127_2_ext, decimal fib161_8_ext) CalculateFibonacciLevels(List<decimal> prices)
        {
            if (prices == null || !prices.Any())
            {
                return (0, 0, 0, 0, 0, 0, 0);
            }

            // Find Swing High and Swing Low from all close prices in the dataset.
            decimal swingHigh = prices.Max();
            decimal swingLow = prices.Min();

            // If Swing High and Swing Low are equal (no price movement).
            if (swingHigh == swingLow)
            {
                return (swingHigh, swingHigh, swingHigh, swingHigh, swingHigh, swingHigh, swingHigh);
            }

            decimal range = swingHigh - swingLow;

            // Fibonacci Retracement Levels (from Swing High downwards).
            decimal fib23_6 = Math.Round(swingHigh - (range * 0.236m), 2);
            decimal fib38_2 = Math.Round(swingHigh - (range * 0.382m), 2);
            decimal fib50 = Math.Round(swingHigh - (range * 0.50m), 2);
            decimal fib61_8 = Math.Round(swingHigh - (range * 0.618m), 2);
            decimal fib78_6 = Math.Round(swingHigh - (range * 0.786m), 2);

            // Fibonacci Extension Levels (from Swing High upwards).
            // Generally calculated from Swing Low to Swing High then projected upwards.
            // But here we use the same range for consistency with defined S/R.
            decimal fib127_2_ext = Math.Round(swingHigh + (range * 0.272m), 2);
            decimal fib161_8_ext = Math.Round(swingHigh + (range * 0.618m), 2);

            return (fib23_6, fib38_2, fib50, fib61_8, fib78_6, fib127_2_ext, fib161_8_ext);
        }
        public async Task AnalyzeStock(Stock stock)
        {
            // Fetch price data and indicators, including historical data for Fibonacci.
            var (currentPrice, ema, rsi, volume, allClosePrices, allHighPrices, allLowPrices, allOpenPrices, timestamps) = await GetPriceAndEMAAndRSIAndVolume(stock.Symbol);

            // Assign fetched values to the Stock object.
            stock.CurrentPrice = Math.Round(currentPrice, 2);
            stock.EMA = Math.Round(ema, 2);
            stock.RSI = Math.Round(rsi, 2);
            stock.Volume = volume;

            // Populate HistoricalPrices for charting.
            stock.HistoricalPrices = new List<HistoricalDataPoint>();
            for (int i = 0; i < allClosePrices.Count; i++)
            {
                stock.HistoricalPrices.Add(new HistoricalDataPoint
                {
                    TimestampMs = timestamps[i] * 1000L, // Store as milliseconds for JavaScript.
                    Price = allClosePrices[i]
                });
            }

            // Calculate additional technical indicators for Wall Street Analysis.
            var (macdLine, signalLine) = CalculateMACD(allClosePrices);
            stock.MACD = macdLine;
            stock.SignalLine = signalLine;

            var (bollingerUpper, bollingerMiddle, bollingerLower) = CalculateBollingerBands(allClosePrices);
            stock.BollingerUpper = bollingerUpper;
            stock.BollingerMiddle = bollingerMiddle;
            stock.BollingerLower = bollingerLower;

            stock.StandardDeviation = CalculateStandardDeviation(allClosePrices, 20); // Using 20-period for standard deviation.

            var (stochK, stochD) = CalculateStochasticOscillator(allHighPrices, allLowPrices, allClosePrices);
            stock.StochasticK = stochK;
            stock.StochasticD = stochD;

            // Calculate support/resistance levels using Fibonacci Retracement.
            var (fib23_6, fib38_2, fib50, fib61_8, fib78_6, fib127_2_ext, fib161_8_ext) = CalculateFibonacciLevels(allClosePrices);

            // Assign Fibonacci values to support/resistance in the Stock object (less deep supports).
            stock.Support1 = fib38_2; // Less deep support
            stock.Support2 = fib50;   // Moderate support
            stock.Resistance1 = fib23_6; // First resistance
            stock.BreakoutResistance = fib161_8_ext; // Strong extension for breakout target

            // Define recommended buy/sell prices (can be based on Fibonacci).
            stock.BuyPrice = Math.Round(stock.Support1, 2); // Recommend buying near first support.
            stock.SellPrice = Math.Round(stock.Resistance1, 2); // Recommend selling near first resistance.

            // Define Take Profit and Stop Loss prices.
            // Take Profit: Could be a higher Fibonacci extension or a significant resistance.
            stock.TakeProfitPrice = Math.Round(fib127_2_ext, 2); // Use 127.2% extension as a take profit target.
            // Stop Loss: Could be a lower Fibonacci support or a recent low.
            stock.StopLossPrice = Math.Round(stock.Support2 * 0.98m, 2); // Set stop loss slightly below Support2 (e.g., 2% below).

            // --- Wall Street Style Analysis Logic ---
            int bullishScore = 0;
            int bearishScore = 0;
            List<string> recommendationDetails = new List<string>();

            // 1. Market Sentiment (Overall Trend)
            if (currentPrice > stock.EMA && macdLine > signalLine && macdLine > 0)
            {
                stock.MarketSentiment = "ขาขึ้น (Uptrend)";
                recommendationDetails.Add("- ภาวะตลาดโดยรวม: ขาขึ้น (Uptrend) ยืนยันโดยราคาอยู่เหนือ EMA และ MACD เป็นบวก");
                bullishScore += 2;
            }
            else if (currentPrice < stock.EMA && macdLine < signalLine && macdLine < 0)
            {
                stock.MarketSentiment = "ขาลง (Downtrend)";
                recommendationDetails.Add("- ภาวะตลาดโดยรวม: ขาลง (Downtrend) ยืนยันโดยราคาอยู่ต่ำกว่า EMA และ MACD เป็นลบ");
                bearishScore += 2;
            }
            else
            {
                stock.MarketSentiment = "เป็นกลาง (Neutral/Sideways)";
                recommendationDetails.Add("- ภาวะตลาดโดยรวม: เป็นกลาง (Neutral/Sideways) ราคาเคลื่อนไหวในกรอบแคบ");
            }

            // 2. Price vs EMA (Trend)
            if (currentPrice > stock.EMA)
            {
                bullishScore++;
                recommendationDetails.Add($"- ราคาปัจจุบัน ({stock.CurrentPrice:N2}) อยู่เหนือ EMA ({stock.EMA:N2}) บ่งชี้แนวโน้มขาขึ้น");
            }
            else if (currentPrice < stock.EMA)
            {
                bearishScore++;
                recommendationDetails.Add($"- ราคาปัจจุบัน ({stock.CurrentPrice:N2}) อยู่ต่ำกว่า EMA ({stock.EMA:N2}) บ่งชี้แนวโน้มขาลง");
            }
            else
            {
                recommendationDetails.Add($"- ราคาปัจจุบัน ({stock.CurrentPrice:N2}) เคลื่อนไหวใกล้ EMA ({stock.EMA:N2}) บ่งชี้การพักตัว");
            }

            // 3. RSI (Momentum)
            if (stock.RSI > 70)
            {
                bearishScore++; // Overbought, potential reversal
                recommendationDetails.Add($"- RSI ({stock.RSI:N2}) สูงกว่า 70 (Overbought) ควรระวังการปรับฐาน");
            }
            else if (stock.RSI < 30)
            {
                bullishScore++; // Oversold, potential rebound
                recommendationDetails.Add($"- RSI ({stock.RSI:N2}) ต่ำกว่า 30 (Oversold) มีโอกาสฟื้นตัว");
            }
            else if (stock.RSI >= 50 && stock.RSI < 70) // Strong bullish momentum
            {
                bullishScore++;
                recommendationDetails.Add($"- RSI ({stock.RSI:N2}) อยู่ในโซนแข็งแกร่ง (50-70) แสดงถึงโมเมนตัมขาขึ้น");
            }
            else if (stock.RSI < 50 && stock.RSI > 30) // Bearish momentum
            {
                bearishScore++;
                recommendationDetails.Add($"- RSI ({stock.RSI:N2}) อยู่ในโซนอ่อนแอ (30-50) แสดงถึงโมเมนตัมขาลง");
            }

            // 4. MACD (Trend & Momentum)
            if (stock.MACD > stock.SignalLine)
            {
                bullishScore++;
                recommendationDetails.Add($"- MACD Line ({stock.MACD:N2}) อยู่เหนือ Signal Line ({stock.SignalLine:N2}) เป็นสัญญาณซื้อ");
            }
            else if (stock.MACD < stock.SignalLine)
            {
                bearishScore++;
                recommendationDetails.Add($"- MACD Line ({stock.MACD:N2}) อยู่ต่ำกว่า Signal Line ({stock.SignalLine:N2}) เป็นสัญญาณขาย");
            }
            else
            {
                recommendationDetails.Add($"- MACD Line และ Signal Line เคลื่อนไหวใกล้กัน บ่งชี้การพักตัว");
            }

            // MACD Histogram (momentum strength) - Check for divergence or strong momentum
            decimal macdHistogram = stock.MACD - stock.SignalLine;
            if (macdHistogram > 0.05m) // Significant positive histogram
            {
                bullishScore++;
                recommendationDetails.Add("- MACD Histogram เป็นบวกอย่างมีนัยสำคัญ บ่งชี้โมเมนตัมขาขึ้นที่แข็งแกร่ง");
            }
            else if (macdHistogram < -0.05m) // Significant negative histogram
            {
                bearishScore++;
                recommendationDetails.Add("- MACD Histogram เป็นลบอย่างมีนัยสำคัญ บ่งชี้โมเมนตัมขาลงที่แข็งแกร่ง");
            }

            // 5. Bollinger Bands (Volatility & Price Extremes)
            decimal bandWidth = stock.BollingerUpper - stock.BollingerLower;
            decimal currentPriceToMiddleBandRatio = currentPrice / stock.BollingerMiddle;

            if (currentPrice > stock.BollingerUpper && currentPriceToMiddleBandRatio > 1.02m) // Price significantly above upper band
            {
                bearishScore += 2; // Overextended, strong potential for pullback
                recommendationDetails.Add($"- ราคาปัจจุบัน ({stock.CurrentPrice:N2}) ทะลุ Upper Bollinger Band ({stock.BollingerUpper:N2}) อย่างมีนัยสำคัญ อาจมีการกลับตัวลง");
            }
            else if (currentPrice < stock.BollingerLower && currentPriceToMiddleBandRatio < 0.98m) // Price significantly below lower band
            {
                bullishScore += 2; // Oversold, strong potential for rebound
                recommendationDetails.Add($"- ราคาปัจจุบัน ({stock.CurrentPrice:N2}) ต่ำกว่า Lower Bollinger Band ({stock.BollingerLower:N2}) อย่างมีนัยสำคัญ อาจมีการกลับตัวขึ้น");
            }
            else if (currentPrice > stock.BollingerMiddle)
            {
                bullishScore++; // Price is above middle band, generally bullish
                recommendationDetails.Add($"- ราคาปัจจุบัน ({stock.CurrentPrice:N2}) อยู่เหนือ Middle Bollinger Band ({stock.BollingerMiddle:N2})");
            }
            else if (currentPrice < stock.BollingerMiddle)
            {
                bearishScore++; // Price is below middle band, generally bearish
                recommendationDetails.Add($"- ราคาปัจจุบัน ({stock.CurrentPrice:N2}) อยู่ต่ำกว่า Middle Bollinger Band ({stock.BollingerMiddle:N2})");
            }
            else
            {
                recommendationDetails.Add($"- ราคาปัจจุบัน ({stock.CurrentPrice:N2}) เคลื่อนไหวใกล้ Middle Bollinger Band ({stock.BollingerMiddle:N2})");
            }

            if (bandWidth < (stock.BollingerMiddle * 0.05m)) // If bandwidth is narrow (e.g., less than 5% of middle band)
            {
                recommendationDetails.Add($"- Bollinger Bands แคบ บ่งชี้ความผันผวนต่ำ อาจเกิดการเคลื่อนไหวรุนแรงในอนาคต (Squeeze)");
            }
            else if (bandWidth > (stock.BollingerMiddle * 0.15m)) // If bandwidth is wide (e.g., more than 15% of middle band)
            {
                recommendationDetails.Add($"- Bollinger Bands กว้าง บ่งชี้ความผันผวนสูง");
            }


            // 6. Stochastic Oscillator (Momentum & Reversal)
            if (stock.StochasticK > 80 && stock.StochasticD > 80 && stock.StochasticK < stock.StochasticD) // Overbought and K crosses below D
            {
                bearishScore += 2; // Strong bearish signal
                recommendationDetails.Add($"- Stochastic (%K:{stock.StochasticK:N2}, %D:{stock.StochasticD:N2}) อยู่ในโซน Overbought และ %K ตัดลงต่ำกว่า %D เป็นสัญญาณขายที่แข็งแกร่ง");
            }
            else if (stock.StochasticK < 20 && stock.StochasticD < 20 && stock.StochasticK > stock.StochasticD) // Oversold and K crosses above D
            {
                bullishScore += 2; // Strong bullish signal
                recommendationDetails.Add($"- Stochastic (%K:{stock.StochasticK:N2}, %D:{stock.StochasticD:N2}) อยู่ในโซน Oversold และ %K ตัดขึ้นเหนือ %D เป็นสัญญาณซื้อที่แข็งแกร่ง");
            }
            else if (stock.StochasticK > 80 || stock.StochasticD > 80) // Just overbought
            {
                bearishScore++;
                recommendationDetails.Add($"- Stochastic (%K:{stock.StochasticK:N2}, %D:{stock.StochasticD:N2}) อยู่ในโซน Overbought ควรระวัง");
            }
            else if (stock.StochasticK < 20 || stock.StochasticD < 20) // Just oversold
            {
                bullishScore++;
                recommendationDetails.Add($"- Stochastic (%K:{stock.StochasticK:N2}, %D:{stock.StochasticD:N2}) อยู่ในโซน Oversold มีโอกาสกลับตัว");
            }


            // 7. Volume Analysis (Confirmation)
            long lowVolumeThreshold = 10_000_000L;
            long highVolumeThreshold = 80_000_000L;

            if (volume > highVolumeThreshold)
            {
                recommendationDetails.Add($"- ปริมาณการซื้อขาย ({stock.Volume:N0}) สูงมาก ยืนยันความสนใจของตลาด");
                if (bullishScore > bearishScore) bullishScore++; // Stronger confirmation for bullish
                else if (bearishScore > bullishScore) bearishScore++; // Stronger confirmation for bearish
            }
            else if (volume < lowVolumeThreshold)
            {
                recommendationDetails.Add($"- ปริมาณการซื้อขาย ({stock.Volume:N0}) ต่ำ บ่งชี้การขาดความสนใจ");
                if (bullishScore > bearishScore) bullishScore--; // Weaken bullish signal
                else if (bearishScore > bullishScore) bearishScore--; // Weaken bearish signal
            }

            // 8. Fibonacci Levels (Support/Resistance)
            string srAnalysis = "";
            decimal fibTolerance = 0.005m; // 0.5% tolerance

            // Check if price is near support
            if (currentPrice >= stock.Support2 * (1 - fibTolerance) && currentPrice <= stock.Support2 * (1 + fibTolerance))
            {
                srAnalysis = $"ราคาปัจจุบัน ({stock.CurrentPrice:N2}) กำลังทดสอบแนวรับ Fibonacci 50% ({stock.Support2:N2}) ซึ่งเป็นแนวรับที่สำคัญ";
                bullishScore += 2;
            }
            else if (currentPrice >= stock.Support1 * (1 - fibTolerance) && currentPrice <= stock.Support1 * (1 + fibTolerance))
            {
                srAnalysis = $"ราคาปัจจุบัน ({stock.CurrentPrice:N2}) กำลังทดสอบแนวรับ Fibonacci 38.2% ({stock.Support1:N2})";
                bullishScore++;
            }
            // Check if price is near resistance
            else if (currentPrice >= stock.Resistance1 * (1 - fibTolerance) && currentPrice <= stock.Resistance1 * (1 + fibTolerance))
            {
                srAnalysis = $"ราคาปัจจุบัน ({stock.CurrentPrice:N2}) กำลังทดสอบแนวต้าน Fibonacci 23.6% ({stock.Resistance1:N2})";
                bearishScore++;
            }
            else if (currentPrice >= stock.BreakoutResistance * (1 - fibTolerance) && currentPrice <= stock.BreakoutResistance * (1 + fibTolerance))
            {
                srAnalysis = $"ราคาปัจจุบัน ({stock.CurrentPrice:N2}) กำลังทดสอบแนวต้านทะลุ Fibonacci 161.8% Extension ({stock.BreakoutResistance:N2})";
                bearishScore += 2; // This is usually a strong bullish signal if it breaks, but if it's just testing, it's resistance.
            }
            else if (currentPrice > stock.BreakoutResistance) // Price above breakout resistance
            {
                srAnalysis = $"ราคาปัจจุบัน ({stock.CurrentPrice:N2}) ทะลุแนวต้าน Fibonacci 161.8% Extension ({stock.BreakoutResistance:N2}) แล้ว - สัญญาณขาขึ้นแข็งแกร่ง";
                bullishScore += 3; // Strong breakout signal
            }
            else if (currentPrice < stock.Support2 * (1 - fibTolerance)) // Price below strong support
            {
                srAnalysis = $"ราคาปัจจุบัน ({stock.CurrentPrice:N2}) หลุดแนวรับ Fibonacci 50% ({stock.Support2:N2}) - สัญญาณขาลงแข็งแกร่ง";
                bearishScore += 3; // Strong breakdown signal
            }
            else
            {
                srAnalysis = $"ราคาปัจจุบัน ({stock.CurrentPrice:N2}) เคลื่อนไหวอยู่ระหว่างแนวรับและแนวต้าน Fibonacci";
            }
            recommendationDetails.Add($"- {srAnalysis}");


            // --- Final Recommendation based on Scores ---
            if (bullishScore > bearishScore + 3) // Very strong bullish advantage
            {
                stock.Status = "สัญญาณซื้อแข็งแกร่ง";
                stock.Recommendation = "Strong Buy (สัญญาณซื้อแข็งแกร่ง)";
            }
            else if (bullishScore > bearishScore + 1) // Moderate bullish advantage
            {
                stock.Status = "ควรซื้อ";
                stock.Recommendation = "Buy (ควรซื้อ)";
            }
            else if (Math.Abs(bullishScore - bearishScore) <= 1) // Scores are close or equal
            {
                stock.Status = "พักตัว/Sideways";
                stock.Recommendation = "Hold / Sideways (ถือ/พักตัว)";
            }
            else if (bearishScore > bullishScore + 1) // Moderate bearish advantage
            {
                stock.Status = "ควรขาย";
                stock.Recommendation = "Sell (ควรขาย)";
            }
            else if (bearishScore > bullishScore + 3) // Very strong bearish advantage
            {
                stock.Status = "สัญญาณขายแข็งแกร่ง";
                stock.Recommendation = "Strong Sell (สัญญาณขายแข็งแกร่ง)";
            }
            else // Default fallback
            {
                stock.Status = "ถือไว้ก่อน";
                stock.Recommendation = "Hold (ถือไว้ก่อน)";
            }

            // --- Override based on existing PurchasePrice logic (Risk Management) ---
            if (stock.PurchasePrice.HasValue && stock.PurchasePrice.Value > 0)
            {
                decimal currentProfitLossPercent = (stock.CurrentPrice - stock.PurchasePrice.Value) / stock.PurchasePrice.Value;

                if (currentProfitLossPercent < -0.07m) // Loss 7% or more
                {
                    stock.Status = "ตัดขาดทุน";
                    stock.Recommendation = "Cut Loss (ตัดขาดทุน)";
                    recommendationDetails.Add($"**!! สำคัญ: คุณขาดทุน {currentProfitLossPercent:P2} จากราคาซื้อเดิม ({stock.PurchasePrice.Value:N2}) ควรพิจารณาตัดขาดทุนเพื่อจำกัดความเสี่ยง !!**");
                }
                else if (currentProfitLossPercent < 0 && currentProfitLossPercent >= -0.07m) // Loss less than 7%
                {
                    if (stock.Status != "ตัดขาดทุน")
                    {
                        stock.Status = "ถือต่อ (ระวัง)";
                        stock.Recommendation = "Hold (ระวัง)";
                    }
                    recommendationDetails.Add($"คุณขาดทุน {currentProfitLossPercent:P2} จากราคาซื้อเดิม ({stock.PurchasePrice.Value:N2}) แต่ยังไม่ถึงจุดตัดขาดทุนที่สำคัญ ควรติดตามสถานการณ์ใกล้ชิด");
                }
                else if (currentProfitLossPercent >= 0.15m) // Profit 15% or more
                {
                    stock.Status = "ควรขาย";
                    stock.Recommendation = "Take Profit (ทำกำไร)";
                    recommendationDetails.Add($"**!! ยินดีด้วย! คุณมีกำไร {currentProfitLossPercent:P2} จากราคาซื้อเดิม ({stock.PurchasePrice.Value:N2}) ควรพิจารณาทำกำไรบางส่วนหรือทั้งหมดเพื่อล็อคผลตอบแทน !!**");
                }
                else if (currentProfitLossPercent > 0 && currentProfitLossPercent < 0.15m) // Profit less than 15%
                {
                    if (stock.Status != "ควรขาย" && stock.Status != "ตัดขาดทุน")
                    {
                        stock.Status = "ถือต่อ (มีกำไร)";
                        stock.Recommendation = "Hold (มีกำไร)";
                    }
                    recommendationDetails.Add($"คุณมีกำไร {currentProfitLossPercent:P2} จากราคาซื้อเดิม ({stock.PurchasePrice.Value:N2}) ควรพิจารณาถือต่อเพื่อรอทำกำไรเพิ่มขึ้น หรือจนกว่าจะถึงแนวต้าน");
                }
            }
            else // Stock not yet purchased
            {
                if (stock.Status.Contains("ซื้อ"))
                {
                    recommendationDetails.Add($"**ยังไม่ได้ซื้อ:** ราคาปัจจุบัน ({stock.CurrentPrice:N2}) อยู่ในโซนที่น่าสนใจสำหรับการเข้าซื้อ ({stock.BuyPrice:N2}) ควรพิจารณาแบ่งไม้ซื้อและตั้งจุดตัดขาดทุนที่ {stock.StopLossPrice:N2} USD");
                    recommendationDetails.Add("สำหรับการเข้าซื้อ ควรพิจารณาแบ่งไม้ซื้อ (ทยอยซื้อ) เพื่อลดความเสี่ยง และตั้งจุดตัดขาดทุนที่ชัดเจน");
                }
                else if (stock.Status.Contains("ถือไว้ก่อน") || stock.Status.Contains("พักตัว") || stock.Status.Contains("รอการยืนยัน"))
                {
                    recommendationDetails.Add($"**ยังไม่ได้ซื้อ:** ราคาปัจจุบัน ({stock.CurrentPrice:N2}) อยู่ในโซนเป็นกลาง ควร 'รอดูสถานการณ์' เพื่อรอสัญญาณที่ชัดเจนกว่านี้ เช่น การทะลุแนวต้าน หรือการลงมาทดสอบแนวรับที่สำคัญ");
                }
                else if (stock.Status.Contains("ขาย") || stock.Status == "ตัดขาดทุน")
                {
                    recommendationDetails.Add($"**ยังไม่ได้ซื้อ:** ราคาปัจจุบัน ({stock.CurrentPrice:N2}) อยู่ในโซนที่สูงและอาจมีการปรับฐานลงมา ควร 'ไม่ควรเข้าซื้อในขณะนี้' และรอดูโอกาสที่ราคาจะปรับตัวลงมาในระดับที่น่าสนใจมากขึ้น");
                }
                else // Cannot analyze
                {
                    recommendationDetails.Add($"**ยังไม่ได้ซื้อ:** ไม่แนะนำให้เข้าซื้อในขณะนี้ เนื่องจากสถานะ '{stock.Status}' หรือข้อมูลไม่เอื้ออำนวย");
                }
            }

            // --- 9. Appropriate Holding Period Recommendation ---
            string holdingPeriodRecommendation = "";

            if (stock.Status == "สัญญาณซื้อแข็งแกร่ง")
            {
                holdingPeriodRecommendation = "**ระยะเวลาการถือครอง:** หุ้นมีแนวโน้มขาขึ้นแข็งแกร่งและมีโมเมนตัมที่ดี เหมาะสำหรับการลงทุนระยะกลางถึงยาว (6 เดือน - 1 ปีขึ้นไป) เพื่อรอการเติบโตของราคา";
            }
            else if (stock.Status == "ควรซื้อ")
            {
                if (stock.RSI <= 30 && currentPrice <= stock.Support1 && volume > lowVolumeThreshold)
                {
                    holdingPeriodRecommendation = "**ระยะเวลาการถือครอง:** หุ้นอยู่ในภาวะ Oversold และทดสอบแนวรับ มีโอกาสเด้งกลับ เหมาะสำหรับการเก็งกำไรระยะสั้น (ไม่เกิน 3 เดือน)";
                }
                else
                {
                    holdingPeriodRecommendation = "**ระยะเวลาการถือครอง:** มีสัญญาณซื้อแต่ยังไม่แข็งแกร่งมากนัก ควรพิจารณาถือระยะกลาง (3-6 เดือน) เพื่อรอดูแนวโน้ม";
                }
            }
            else if (stock.Status == "สัญญาณขายแข็งแกร่ง")
            {
                holdingPeriodRecommendation = "**ระยะเวลาการถือครอง:** หุ้นมีแนวโน้มขาลงแข็งแกร่ง ควรพิจารณาขายทำกำไรหรือลดสัดส่วนการลงทุนในระยะสั้น (ไม่เกิน 3 เดือน) เพื่อจำกัดความเสี่ยง";
            }
            else if (stock.Status == "ควรขาย")
            {
                if (stock.RSI >= 70 && currentPrice >= stock.Resistance1 && volume > lowVolumeThreshold)
                {
                    holdingPeriodRecommendation = "**ระยะเวลาการถือครอง:** หุ้นอยู่ในภาวะ Overbought และชนแนวต้าน ควรพิจารณาขายทำกำไรหรือลดสัดส่วนการลงทุนในระยะสั้น (ไม่เกิน 3 เดือน)";
                }
                else if (stock.PurchasePrice.HasValue && stock.CurrentPrice < stock.PurchasePrice.Value && stock.Status == "ตัดขาดทุน")
                {
                    holdingPeriodRecommendation = "**ระยะเวลาการถือครอง:** หากถืออยู่และขาดทุนถึงจุดตัดขาดทุน ควรพิจารณาตัดขาดทุนในระยะสั้น เพื่อจำกัดความเสี่ยงและหาโอกาสลงทุนใหม่";
                }
                else
                {
                    holdingPeriodRecommendation = "**ระยะเวลาการถือครอง:** มีสัญญาณขายแต่ยังไม่ชัดเจนนัก ควรพิจารณาลดความเสี่ยงในระยะกลาง (3-6 เดือน)";
                }
            }
            else if (stock.Status == "พักตัว/Sideways" || stock.Status == "ถือไว้ก่อน" || stock.Status == "รอการยืนยัน")
            {
                if (stock.PurchasePrice.HasValue && stock.CurrentPrice > stock.PurchasePrice.Value) // If profitable but advised to hold
                {
                    holdingPeriodRecommendation = "**ระยะเวลาการถือครอง:** หากมีกำไร ควรพิจารณาถือต่อในระยะกลาง (3-6 เดือน) เพื่อรอทำกำไรเพิ่มขึ้น หรือจนกว่าจะถึงแนวต้านที่สำคัญ";
                }
                else if (stock.PurchasePrice.HasValue && stock.CurrentPrice < stock.PurchasePrice.Value) // If losing but advised to hold
                {
                    holdingPeriodRecommendation = "**ระยะเวลาการถือครอง:** หากขาดทุนและยังไม่ถึงจุดตัดขาดทุน ควรพิจารณาถือต่อในระยะกลาง (3-6 เดือน) เพื่อรอการฟื้นตัว";
                }
                else // Not yet purchased or at breakeven
                {
                    holdingPeriodRecommendation = "**ระยะเวลาการถือครอง:** หุ้นอยู่ในช่วงพักตัวหรือไม่มีแนวโน้มชัดเจน ควร 'รอดูสถานการณ์' ในระยะสั้น (ไม่เกิน 3 เดือน) ก่อนตัดสินใจลงทุนระยะยาว";
                }
            }
            else if (stock.Status == "ตัดขาดทุน") // If primary status is overridden to cut loss
            {
                holdingPeriodRecommendation = "**ระยะเวลาการถือครอง:** หากถืออยู่และขาดทุนถึงจุดตัดขาดทุน ควรพิจารณาตัดขาดทุนในระยะสั้น เพื่อจำกัดความเสี่ยงและหาโอกาสลงทุนใหม่";
            }
            else if (stock.Status == "ไม่สามารถวิเคราะห์ได้")
            {
                holdingPeriodRecommendation = "**ระยะเวลาการถือครอง:** ไม่สามารถให้คำแนะนำระยะเวลาการถือครองได้ เนื่องจากข้อมูลไม่สมบูรณ์หรือมีข้อผิดพลาด";
            }

            if (!string.IsNullOrEmpty(holdingPeriodRecommendation))
            {
                recommendationDetails.Add(holdingPeriodRecommendation);
            }

            stock.RecommendationDetail = string.Join("\n- ", recommendationDetails);
        }
    }
}

namespace check_Invest.Models
{
    public class HistoricalDataPoint
    {
        public long TimestampMs { get; set; } // Changed to long for Unix Timestamp in milliseconds
        public decimal Price { get; set; }
    }

    public class Stock
    {
        public string Symbol { get; set; } // Stock symbol
        public string Name { get; set; } // Stock name
        public decimal CurrentPrice { get; set; } // Current price
        public decimal EMA { get; set; } // Exponential Moving Average
        public decimal RSI { get; set; } // Relative Strength Index
        public long Volume { get; set; } // Trading volume

        // New Technical Indicators for Wall Street Analysis
        public decimal MACD { get; set; } // Moving Average Convergence Divergence Line
        public decimal SignalLine { get; set; } // Signal Line for MACD
        public decimal BollingerUpper { get; set; } // Upper Bollinger Band
        public decimal BollingerMiddle { get; set; } // Middle Bollinger Band (SMA)
        public decimal BollingerLower { get; set; } // Lower Bollinger Band
        public decimal StandardDeviation { get; set; } // Standard Deviation (for Bollinger Bands)
        public decimal StochasticK { get; set; } // Stochastic Oscillator %K
        public decimal StochasticD { get; set; } // Stochastic Oscillator %D

        // Refined status
        public string Status { get; set; } // Status: "Strong Buy", "Buy", "Weak Buy", "Sideways", "Wait for Confirmation", "Weak Sell", "Sell", "Strong Sell", "Cut Loss", "Cannot Analyze"
        public string Recommendation { get; set; } // Main recommendation (status summary)
        public string RecommendationDetail { get; set; } // Detailed recommendation
        public decimal BuyPrice { get; set; } // Recommended buy price
        public decimal SellPrice { get; set; } // Recommended sell price
        public decimal Support1 { get; set; } // Support Level 1
        public decimal Support2 { get; set; } // Support Level 2
        public decimal Resistance1 { get; set; } // Resistance Level 1
        public decimal BreakoutResistance { get; set; } // Breakout Resistance
        public string MarketSentiment { get; set; } // Overall market sentiment (e.g., "Neutral", "Uptrend", "Downtrend")

        // Add this property if you want to analyze "Cut Loss" based on original purchase price
        public decimal? PurchasePrice { get; set; }
        public decimal? TakeProfitPrice { get; set; } // Take Profit Price from strategy
        public decimal? StopLossPrice { get; set; }  // Stop Loss Price from strategy
        public List<HistoricalDataPoint> HistoricalPrices { get; set; } // Historical prices for charting
    }
}
