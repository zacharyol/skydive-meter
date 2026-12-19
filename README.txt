SKYDIVE METER  |  Windows x64  |  Independent community utility

Extract the ZIP into a new folder. Open SkydiveMeter.exe. No administrator
access, login, API key or installer is required by the meter. The executable
is unsigned. Review Meter.cs or build it yourself before running if preferred.

Choose Rates to set assumptions. The example values are illustrative.
Use the X to exit. Minimize to hide the overlay. The meter runs only while open.

WHAT IT READS
The meter uses the current Windows profile. It scans local desktop session
logs in %USERPROFILE%\.codex\sessions and reads task records from local
primary.sqlite3 databases in %USERPROFILE%\.codex\skydive\tasks.
These files can contain private conversations. The meter processes usage
and timing information locally. It checks running process names and Windows
microphone session state. It does not capture audio, sign in, upload data,
use analytics or contact a server. It does not read credential files.
Separate accounts using one Windows profile can have mixed log histories.
Use separate Windows profiles for isolation. The overlay is visible in
screen shares. No session files are needed from the person distributing it.

DATA STORED
Rate settings, calibration totals, position and listening intervals are saved by the meter under
%LOCALAPPDATA%\SkydiveMeterPublic (rates.txt and listening.tsv, plus a
temporary file during saves). The meter uses the last seven days of
listening intervals. Close it and delete that folder to clear its settings
and listening history. Removing the extracted files uninstalls the app.
It never needs an uploaded copy of your logs or your settings.

LIMITS
Desktop app versions and log availability affect results. A missing reading
does not mean zero actual use. The GPT panel uses local desktop task logs.
Shared usage is the most recent matching log reading, not a live API query.
Skydive estimates combine task intervals with detected or manually timed
listening, counting overlap once. Microphone access is only a proxy for
listening. Use the manual timer if needed. Listening before installation
or while closed cannot be reconstructed. Token speed, weekly hours and
USD conversions are assumptions. Estimates are not a bill.

OPTIONAL SOURCE BUILD
In Windows PowerShell, from the folder containing Meter.cs with .NET Framework 4.8,
run the following to compile a separate executable.

& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /debug- /optimize+ /target:winexe /out:LocalMeter.exe Meter.cs

MOVING THE OVERLAY
Drag the left side of the title bar to any monitor. The last position is
saved to position.txt in the same local settings folder.

AUTOMATIC CALIBRATION
The meter checks for numeric weekly quota headers in recent local
.codex\logs_2.sqlite entries using a read-only query. No network calls
are made. The meter reads task and token event timestamps across local
sessions to reject GPT activity. It waits 90 seconds after that activity.
A task without updates for 15 minutes is treated as stale. Leave the meter
running during a Skydive-only interval. Avoid other usage on all devices.
If automatic readings are sparse, click Calibrate to enter the weekly
percentage LEFT before and after the interval. Use readings from the same
week. Wait for at least 2 percentage points of change and 60 seconds of
activity within four hours. Gaps in monitoring can cancel a sample.

Learned weekly hours = total clean seconds / (36 x percentage points).
This updates weekly estimates and forecasts only. It cannot measure actual
tokens or billing. Rounding, unlogged activity, other devices, delayed
reports and missed microphone detection can affect results. Defaults remain
in use until an eligible sample completes. Changes to weekly hours or credit
speed reset learning. Click Calibrate to reset manually after switching
accounts. Only settings and aggregate sample seconds and percentage points
are saved in calibration.txt under the local settings folder.

