# PowerShell script to convert init-only properties to traditional properties
# This helps fix CS0518 errors in .NET Standard 2.1

param(
    [string]$Path = "src/SharpQLite.Core",
    [switch]$DryRun = $false
)

function Convert-InitProperty {
    param(
        [string]$Content,
        [string]$PropertyName,
        [string]$PropertyType
    )

    # Pattern to match init-only properties
    $pattern = "public\s+$PropertyType\s+$PropertyName\s*{\s*get;\s*init;\s*}"

    # Replace with traditional getter
    $replacement = "public $PropertyType $PropertyName { get; }"

    return $Content -replace $pattern, $replacement
}

function Add-Constructor {
    param(
        [string]$Content,
        [string]$ClassName,
        [array]$Properties
    )

    # Check if constructor already exists
    if ($Content -match "public $ClassName\(") {
        return $Content
    }

    # Find the class opening brace
    $classMatch = [regex]::Match($Content, "public\s+(?:sealed\s+)?class\s+$ClassName\s*\{")
    if (!$classMatch.Success) {
        return $Content
    }

    # Generate constructor parameters and body
    $constructorParams = @()
    $constructorBody = @()

    foreach ($prop in $Properties) {
        $paramName = (Get-Culture).TextInfo.ToLower($prop.Name.Substring(0, 1)) + $prop.Name.Substring(1)
        $constructorParams += "$($prop.Type) $paramName")
        $constructorBody += "            $prop.Name = $paramName;"
    }

    $constructorSignature = "public $ClassName($($constructorParams -join ', '))"
    $constructor = @"

        /// <summary>
        /// Initializes new $ClassName
        /// </summary>
        public $ClassName($($constructorParams -join ', '))
        {
$($constructorBody -join "`n")
        }
"@

    # Insert constructor after class opening
    $insertPos = $classMatch.Index + $classMatch.Length
    return $Content.Insert($insertPos, $constructor)
}

function Get-InitProperties {
    param([string]$Content)

    $pattern = "public\s+(\w+(?:<[^>]+>)?)\s+(\w+)\s*{\s*get;\s*init;\s*}"
    $matches = [regex]::Matches($Content, $pattern)

    $properties = @()
    foreach ($match in $matches) {
        $properties += @{
            Type = $match.Groups[1].Value
            Name = $match.Groups[2].Value
        }
    }

    return $properties
}

function Process-File {
    param([string]$FilePath)

    Write-Host "Processing: $FilePath"

    $content = Get-Content -Path $FilePath -Raw

    if (-not $content) {
        return
    }

    # Find all init-only properties
    $initProperties = Get-InitProperties -Content $content

    if ($initProperties.Count -eq 0) {
        Write-Host "  No init-only properties found"
        return
    }

    Write-Host "  Found $($initProperties.Count) init-only properties"

    # Convert each init property to traditional property
    foreach ($prop in $initProperties) {
        $content = Convert-InitProperty -Content $content -PropertyName $prop.Name -PropertyType $prop.Type
    }

    # Find the class name
    $classMatch = [regex]::Match($content, "public\s+(?:sealed\s+)?class\s+(\w+)")
    if ($classMatch.Success) {
        $className = $classMatch.Groups[1].Value

        if (-not $DryRun) {
            # Add constructor if needed
            $content = Add-Constructor -Content $content -ClassName $className -Properties $initProperties

            # Save the file
            Set-Content -Path $FilePath -Value $content -NoNewline
            Write-Host "  Updated $className with constructor"
        } else {
            Write-Host "  Would update $className with constructor (Dry run)"
        }
    }
}

# Main execution
Write-Host "Fixing init-only properties for .NET Standard 2.1 compatibility"
Write-Host "Path: $Path"
Write-Host "Dry run: $DryRun"
Write-Host ""

if ($DryRun) {
    Write-Host "DRY RUN MODE - No files will be modified"
    Write-Host ""
}

# Find all C# files
$files = Get-ChildItem -Path $Path -Filter "*.cs" -Recurse

foreach ($file in $files) {
    try {
        Process-File -FilePath $file.FullName
    }
    catch {
        Write-Host "Error processing $($file.FullName): $_" -ForegroundColor Red
    }
}

Write-Host ""
Write-Host "Completed processing $($files.Count) files"