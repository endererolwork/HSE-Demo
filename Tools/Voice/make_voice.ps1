# Generates the nurse's voice lines with the Windows speech engine (offline, no account needed).
# Run: powershell -ExecutionPolicy Bypass -File Tools/Voice/make_voice.ps1
# Output: Assets/HSE/Resources/Voice/<key>.wav, loaded by HSE.Training.Audio.NurseVoice at runtime.
param([string]$Voice = "Microsoft Zira Desktop")

Add-Type -AssemblyName System.Speech
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$out = Join-Path $root "Assets\HSE\Resources\Voice"
New-Item -ItemType Directory -Force $out | Out-Null

# Patient MRN -> name, as in Assets/HSE/Editor/PatientLibrary.cs
$patients = [ordered]@{
    "20460718" = "Mister Peter Glynne"
    "20511342" = "Mister Ender Erol"
    "20398805" = "Mister Ali Erol"
    "20277610" = "Missus Margaret Hughes"
    "20633157" = "Mister Samuel Okafor"
}

$lines = [ordered]@{}
foreach ($mrn in $patients.Keys) {
    $n = $patients[$mrn]
    $lines["Greeting_$mrn"] = "Good morning, $n. I'm your nurse today. How are you feeling?"
}
$lines["Consent"] = "Your doctor has asked for some blood tests. I'd like to take a small blood sample from your arm. Is that okay with you?"
$lines["Tourniquet"] = "I'm putting a band on your arm now. It will feel a little tight."
$lines["Needle"] = "Small scratch now. Try to keep your arm still."
$lines["Done"] = "All done. Thank you. Please press on the gauze for a moment."

$s = New-Object System.Speech.Synthesis.SpeechSynthesizer
$s.SelectVoice($Voice)
$s.Rate = -1
$fmt = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(22050, [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen, [System.Speech.AudioFormat.AudioChannel]::Mono)
foreach ($key in $lines.Keys) {
    $path = Join-Path $out "$key.wav"
    $s.SetOutputToWaveFile($path, $fmt)
    $s.Speak($lines[$key])
    "$key -> $path"
}
$s.SetOutputToNull()
$s.Dispose()
