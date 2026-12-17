using System.Reflection.PortableExecutable;
using CoordinateSharp;

namespace IlluminationScheduleGen
{
	internal class Program
	{
		static void Main(string[] args)
		{
			var tasmotaHost = "192.168.88.148";

			var scheduleStart = new DateTimeOffset(DateTime.Today);

			var timeOffset = DateTimeOffset.Now.Offset;

			var morningSwitchOnTime = TimeSpan.FromHours(6.5);
			var eveningSwitchOffTime = TimeSpan.FromHours(23.5);

			var weekendMorningSwitchOnTime = TimeSpan.FromHours(8.0);
			var weekendEveningSwitchOffTime = TimeSpan.FromHours(24.5);

			// shifts applied to civil dawn (morning switch off) and civil dusk (evening switch on)
			var sunriseShift = TimeSpan.FromMinutes(0);
			var sunsetShift = TimeSpan.FromMinutes(0);

			// format: MM-DD, at these days, at evening illumination will not be switched off
			var wholeNightIlluminationDaysDefault = true;
			var wholeNightIlluminationDays = new List<string>
			{
				"12-25",
				"12-31"
			};

			for (var i = 0;i < args.Length; i++)
			{
				if (args[i] == "--start")
				{
					scheduleStart = DateTimeOffset.Parse(args[++i]).LocalDateTime.Date;
				}
				else if(args[i] == "--tasmota-host")
				{
					tasmotaHost = args[++i];
				}
				else if (args[i] == "--offset")
				{
					timeOffset = TimeSpan.FromHours(int.Parse(args[++i]));
				}
				else if (args[i] == "--sunrise-shift")
				{
					sunriseShift = TimeSpan.FromMinutes(int.Parse(args[++i]));
				}
				else if (args[i] == "--sunset-shift")
				{
					sunsetShift = TimeSpan.FromMinutes(int.Parse(args[++i]));
				}
				else if (args[i] == "--morning-switch-on")
				{
					morningSwitchOnTime = TimeSpan.FromHours(double.Parse(args[++i]));
				}
				else if (args[i] == "--weekend-morning-switch-on")
				{
					weekendMorningSwitchOnTime = TimeSpan.FromHours(double.Parse(args[++i]));
				}
				else if (args[i] == "--evening-switch-off")
				{
					eveningSwitchOffTime = TimeSpan.FromHours(double.Parse(args[++i]));
				}
				else if (args[i] == "--weekend-evening-switch-off")
				{
					weekendEveningSwitchOffTime = TimeSpan.FromHours(double.Parse(args[++i]));
				}
				else if (args[i] == "--whole-day-illumination")
				{
					if (wholeNightIlluminationDaysDefault)
					{
						wholeNightIlluminationDaysDefault = false;
						wholeNightIlluminationDays = new List<string>();
					}
					wholeNightIlluminationDays.Add(args[++i]);
				}
			}

			Console.WriteLine($"# light on/off schedule from {scheduleStart}.");
			Console.WriteLine($"# time offset: {timeOffset}");
			Console.WriteLine($"# morning switch on: {morningSwitchOnTime} (weekend: {weekendMorningSwitchOnTime})");
			Console.WriteLine($"# evening switch off: {eveningSwitchOffTime} (weekend: {weekendEveningSwitchOffTime})");
			Console.WriteLine();

			var switchOnCmd = $"curl http://{tasmotaHost}/cm?cmnd=Power\\%20ON";
			var switchOffCmd = $"curl http://{tasmotaHost}/cm?cmnd=Power\\%20OFF";

			var day4Calculate = scheduleStart;
			var stopCondition = new HashSet<string>();

			while (true)
			{
				var stopkey = $"{day4Calculate.Month:D2}-{day4Calculate.Day:D2}";

				if (stopCondition.Contains(stopkey))
					break;

				stopCondition.Add(stopkey);

				var cel = Celestial.CalculateCelestialTimes(53.893009, 27.567444, day4Calculate.LocalDateTime, timeOffset.Hours);

				// civil twilight: switch off at civil dawn (morning), switch on at civil dusk (evening)
				var civilDawn = cel.AdditionalSolarTimes?.CivilDawn?.TimeOfDay;
				var civilDusk = cel.AdditionalSolarTimes?.CivilDusk?.TimeOfDay;

				var day = new DateTimeOffset(day4Calculate.Year, day4Calculate.Month, day4Calculate.Day, 0, 0, 0, timeOffset);

				Console.WriteLine($"# {day:dd MMM yyyy, ddd}");

				var isMorningWeekend = day.DayOfWeek == DayOfWeek.Saturday || day.DayOfWeek == DayOfWeek.Sunday;
				var morningSwitchOn = day + (isMorningWeekend ? weekendMorningSwitchOnTime : morningSwitchOnTime);
				DateTimeOffset? morningSwitchOff = civilDawn.HasValue ? day + civilDawn.Value + sunriseShift : null;

				var isEveningWeekend = day.DayOfWeek == DayOfWeek.Friday || day.DayOfWeek == DayOfWeek.Saturday;
				DateTimeOffset? eveningSwitchOn = civilDusk.HasValue ? day + civilDusk.Value + sunsetShift : null;
				var eveningSwitchOff = day + (isEveningWeekend ? weekendEveningSwitchOffTime : eveningSwitchOffTime);

				if (civilDawn == null)
				{
					Console.WriteLine("# No civil dawn");
				}
				else if (morningSwitchOff!.Value - morningSwitchOn > TimeSpan.Zero)
				{
					Console.WriteLine($"{morningSwitchOn.Minute} {morningSwitchOn.Hour} {morningSwitchOn.Day} {morningSwitchOn.Month} * {switchOnCmd}");
					var off = morningSwitchOff.Value;
					Console.WriteLine($"{off.Minute} {off.Hour} {off.Day} {off.Month} * {switchOffCmd}");
				}
				else
				{
					Console.WriteLine("# No morning illumination");
				}

				if (civilDusk == null)
				{
					Console.WriteLine("# No civil dusk");
				}
				else if (eveningSwitchOff - eveningSwitchOn!.Value > TimeSpan.Zero)
				{
					var on = eveningSwitchOn.Value;
					Console.WriteLine($"{on.Minute} {on.Hour} {on.Day} {on.Month} * {switchOnCmd}");

					if (!wholeNightIlluminationDays.Contains($"{day.Month:D2}-{day.Day:D2}"))
					{
						Console.WriteLine($"{eveningSwitchOff.Minute} {eveningSwitchOff.Hour} {eveningSwitchOff.Day} {eveningSwitchOff.Month} * {switchOffCmd}");
					}
				}
				else
				{
					Console.WriteLine("# No evening illumination");
				}

				Console.WriteLine("");

				day4Calculate += TimeSpan.FromDays(1);
			}
		}
	}
}