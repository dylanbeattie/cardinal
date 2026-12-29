# Opens a Beyond Compare folder compare from a link on a web page:
#
#   bcompare://compare?left=<folder>&right=<folder>
#
# Both folders are URL-encoded full paths. install.ps1 registers this script as
# the handler for bcompare:// links, and Windows passes it the whole URL.
#
# Any web page can link to bcompare://, so nothing from the URL reaches the
# command line except two folders that exist on a lettered drive.
#
# -DryRun prints the command without running it, and throws errors where the
# handler would show them in a message box.

param(
	[Parameter(Mandatory)][string] $Url,
	[switch] $DryRun
)

$ErrorActionPreference = 'Stop'

# Folders to leave out of the compare: build output, not code.
$filters = '/filters=-bin\;-obj\;-.vs\;-node_modules\'

function Find-BeyondCompare {
	$found = 5, 4 |
		ForEach-Object { Join-Path $env:ProgramFiles "Beyond Compare $_\BCompare.exe" } |
		Where-Object { Test-Path -LiteralPath $_ } |
		Select-Object -First 1
	if (-not $found) { throw "Beyond Compare isn't installed in $env:ProgramFiles." }
	$found
}

function Read-Query([uri] $uri) {
	$values = @{}
	foreach ($pair in $uri.Query.TrimStart('?').Split('&', [StringSplitOptions]::RemoveEmptyEntries)) {
		$name, $value = $pair.Split('=', 2)
		$values[$name] = [uri]::UnescapeDataString("$value")
	}
	$values
}

function Resolve-Folder([hashtable] $query, [string] $name) {
	$path = $query[$name]
	if (-not $path) { throw "The link has no '$name' folder." }
	if ($path -notmatch '^[A-Za-z]:\\' -or $path.Contains('"')) {
		throw "The '$name' folder must be a full path on a lettered drive: $path"
	}
	if (-not (Test-Path -LiteralPath $path -PathType Container)) {
		throw "The '$name' folder doesn't exist: $path"
	}
	(Get-Item -LiteralPath $path).FullName
}

try {
	$uri = [uri] $Url
	if ($uri.Scheme -ne 'bcompare' -or $uri.Host -ne 'compare') {
		throw "Expected bcompare://compare?left=...&right=..., but got: $Url"
	}

	$query = Read-Query $uri
	$left = Resolve-Folder $query 'left'
	$right = Resolve-Folder $query 'right'
	$exe = Find-BeyondCompare

	if ($DryRun) { return "$exe | $left | $right | $filters" }
	& $exe $left $right $filters
}
catch {
	if ($DryRun) { throw }
	Add-Type -AssemblyName System.Windows.Forms
	[System.Windows.Forms.MessageBox]::Show($_.Exception.Message, 'bcompare:// link') | Out-Null
	exit 1
}
