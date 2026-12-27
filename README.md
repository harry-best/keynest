# Keynest

Open dist\Keynest.exe on Windows with the .NET 11 Desktop Runtime installed. Keep the files in dist together. Choose and confirm a four-digit PIN on first use.

Select Add key and fill in Service, Name and Key. Type a new category or choose an existing one. Categories disappear when their last key is moved or deleted. Optional expiry dates are reminders only. Keynest does not contact providers or revoke keys.

The local file at %LOCALAPPDATA%\Keynest\keys.vault contains a random 32-byte salt and a Windows DPAPI CurrentUser encrypted payload. The PIN supplies additional entropy through PBKDF2-HMAC-SHA256 with 600,000 iterations. Keep access to your Windows profile and remember the PIN. There is no recovery feature. A four-digit PIN offers limited resistance to guessing by someone with access to your Windows account. The 30-second delay after five failures applies within the running app.

The app locks after five minutes without keyboard, click or wheel input and when Windows locks. Unsaved edits are discarded. Copied keys can be read by clipboard tools. Keynest attempts to clear its clipboard entry after 30 seconds, on locking or when closing, provided the clipboard has not changed.

## Build and test

From this folder in PowerShell with .NET 11 SDK installed, run

    dotnet restore --source .
    dotnet publish -c Release --no-restore -o dist

Run the UI smoke test with temporary dummy data in a Windows desktop session

    dotnet build --no-restore -p:DefineConstants=SMOKE
    dotnet bin/Debug/net11.0-windows/Keynest.dll
    Get-Content obj/smoke.txt

The test also writes window previews in obj.
