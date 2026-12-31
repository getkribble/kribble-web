# Installs or updates the kribble command for the current user, with its own copy of Node.js:
#
#   irm https://getkribble.com/install.ps1 | iex
& {
  $ErrorActionPreference = 'Stop'
  $ProgressPreference = 'SilentlyContinue' # the progress bar of Windows PowerShell slows downloads down

  $nodeDownloads = 'https://nodejs.org/dist/latest-v26.x'
  $package = '@kribble/cli'
  $folder = Join-Path $env:USERPROFILE '.kribble'
  $program = Join-Path $folder 'program'
  $newProgram = "$program.new"
  $commands = Join-Path $program 'bin'

  function Get-Processor {
    # A 32-bit PowerShell has the real processor in the second variable.
    $processors = $env:PROCESSOR_ARCHITECTURE, $env:PROCESSOR_ARCHITEW6432
    if ($processors -contains 'ARM64') { return 'arm64' }
    if ($processors -contains 'AMD64') { return 'x64' }
    throw 'Kribble needs a 64-bit Windows.'
  }

  function Install-Node {
    $checksums = Join-Path $newProgram 'checksums'
    Invoke-WebRequest "$nodeDownloads/SHASUMS256.txt" -OutFile $checksums -UseBasicParsing
    # A line has the checksum and the name, such as node-v26.15.1-win-x64.zip.
    $line = Get-Content $checksums | Where-Object { $_ -like "*-win-$(Get-Processor).zip" }
    $checksum, $archive = $line -split '  '

    Write-Host "Downloading $archive"
    $file = Join-Path $newProgram $archive
    Invoke-WebRequest "$nodeDownloads/$archive" -OutFile $file -UseBasicParsing
    if ((Get-FileHash $file -Algorithm SHA256).Hash -ne $checksum) { throw 'The download is damaged. Try again.' }

    New-Item "$newProgram\node" -ItemType Directory | Out-Null
    & "$env:SystemRoot\System32\tar.exe" -xf $file -C "$newProgram\node" --strip-components=1
    if ($LASTEXITCODE -ne 0) { throw "The archive can't be unpacked." }
    Remove-Item $file, $checksums
  }

  function Install-Package {
    Write-Host "Installing $package"
    $npm = "$newProgram\node\node_modules\npm\bin\npm-cli.js"
    $options = '--prefix', "$newProgram\cli", '--no-audit', '--no-fund', '--no-update-notifier', '--loglevel=error'
    & "$newProgram\node\node.exe" $npm install @options "$package@latest"
    if ($LASTEXITCODE -ne 0) { throw "npm couldn't install $package." }
  }

  # The second one is for Git Bash.
  function Add-Commands {
    New-Item "$newProgram\bin" -ItemType Directory | Out-Null
    $main = 'cli/node_modules/@kribble/cli/bin/engine.mjs'
    Set-Content "$newProgram\bin\kribble.cmd" "@`"%~dp0..\node\node.exe`" `"%~dp0..\$main`" %*"
    $lines = '#!/bin/sh', 'program=$(dirname "$0")/..', "exec `"`$program/node/node.exe`" `"`$program/$main`" `"`$@`"", ''
    [IO.File]::WriteAllText("$newProgram\bin\kribble", $lines -join "`n")
  }

  # Windows can't delete a running program, such as one that an AI app started, but it can rename its folder.
  function Install-Program {
    $oldProgram = "$program.old-$(Get-Date -Format yyyyMMddHHmmss)"
    try {
      if (Test-Path $program) { [IO.Directory]::Move($program, $oldProgram) }
      [IO.Directory]::Move($newProgram, $program)
    } catch {
      if ((Test-Path $oldProgram) -and -not (Test-Path $program)) { [IO.Directory]::Move($oldProgram, $program) }
      throw "Kribble can't be replaced while its files are in use. Close your editor and AI apps, then try again."
    }
  }

  function Remove-OldPrograms {
    Get-ChildItem $folder -Directory | Where-Object Name -Like 'program.*' |
      Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
  }

  # Keeps variables such as %USERPROFILE% in the PATH, which .NET's own method would replace with their values.
  function Add-ToPath {
    $key = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey('Environment')
    $path = $key.GetValue('Path', '', 'DoNotExpandEnvironmentNames')
    if (($path -split ';') -notcontains $commands) {
      $key.SetValue('Path', "$commands;$path".TrimEnd(';'), 'ExpandString')
      # Tells running programs about the change.
      [Environment]::SetEnvironmentVariable('KRIBBLE_INSTALLER', $null, 'User')
    }
    if (($env:Path -split ';') -notcontains $commands) { $env:Path = "$commands;$env:Path" }
  }

  # Such as one that was installed with npm.
  function Show-OtherCopy {
    $other = Get-Command kribble -All -ErrorAction SilentlyContinue | Where-Object Source -NotLike "$commands\*" |
      Select-Object -First 1
    if ($other) {
      Write-Host "There is another copy, which new terminals may use instead: $($other.Source)"
      Write-Host "If you installed it with npm, remove it: npm uninstall -g $package"
    }
  }

  New-Item $folder -ItemType Directory -Force | Out-Null
  Remove-OldPrograms
  New-Item $newProgram -ItemType Directory -Force | Out-Null
  try {
    Install-Node
    Install-Package
    Add-Commands
    $version = & "$newProgram\bin\kribble.cmd" version
    if ($LASTEXITCODE -ne 0) { throw "Kribble doesn't start on this system." }
    Install-Program
  } finally {
    Remove-OldPrograms
  }

  Write-Host "Kribble $version is installed."
  Show-OtherCopy
  Add-ToPath
}
