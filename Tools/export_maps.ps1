# Re-exports the Blender maps to the game (needs Blender 5.2): Assets/Resources/Maps/<id>, and each map's own
# versions for small matches with one site's half shut by hand (Maps/<id>/closedA, closedB; a map without one gets
# walls from the game). Only the maps named on the command line, or all of them:
#   powershell -ExecutionPolicy Bypass -File Tools/export_maps.ps1 [dune bone ...]
param([Parameter(ValueFromRemainingArguments = $true)][string[]] $only)
$project = Split-Path $PSScriptRoot -Parent
$blender = "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe"
# Map id, folder under Maps/<id> ("" for the map itself, closedA / closedB), its .blend in Art/Blender, the
# markers Tools/maps/<name>.json adds (spawns and sites for a map made without them, a fence across a gap; "" for none),
# and for a map with models from BlenderKit in it what Tools/map_props.py does with them: "none" leaves them out, "only"
# makes light copies of them (Maps/<id>/props) and "new" of those the normal map does not have (a closed version's fences).
$maps = @(
    @("village", "", "village_map.blend", ""),
    @("village", "closedA", "village_closedA.blend", ""),
    @("village", "closedB", "village_closedB.blend", ""),
    @("halloween", "", "halloween_map.blend", ""),
    @("halloween", "closedA", "halloween_closedA.blend", ""),
    @("halloween", "closedB", "halloween_closedB.blend", ""),
    @("industrial", "", "industrialnorm.blend", ""),
    @("industrial", "closedA", "industrialClosed_A.blend", ""),
    @("industrial", "closedB", "industrial_closedB.blend", ""),
    @("dune", "", "dunenorm.blend", "dune"),
    @("dune", "closedA", "dune_closedA.blend", "dune_closed"),
    @("dune", "closedB", "dune_closedB.blend", "dune_closed"),
    @("bone", "", "bone_map.blend", "bone"),
    # Made by Tools/christmas_dress.py from the Village (hidden in the game until December, MapCatalog).
    @("christmas", "", "christmas_map.blend", ""),
    @("christmas", "closedA", "christmas_closedA.blend", ""),
    @("christmas", "closedB", "christmas_closedB.blend", ""),
    # Built from the owner's drawing by Tools/street_map.py in 1.22.11, then finished by the owner in Blender, and made twice
    # as big out of the owner's files (street_small*.blend) by Tools/street_bigger.py in 1.22.18.
    @("street", "", "street_map.blend", "street", "none"),
    @("street", "props", "street_map.blend", "", "only"),
    @("street", "closedA", "street_closedA.blend", "street_closedA", "new", "street_map.blend"),
    @("street", "closedB", "street_closedB.blend", "street_closedB", "new", "street_map.blend")
)
foreach ($map in $maps) {
    $id, $version, $blend, $markers, $models, $normal = $map
    if ($only -and $only -notcontains $id) { continue }
    $out = Join-Path $project "Assets\Resources\Maps\$id"
    $extra = @()
    if ($models -eq "none") { $extra += @("--props", "none") }
    if ($models -eq "only") { $extra += @("--props", "only") }
    if ($models -eq "new") {
        $extra += @("--props", "only", "--except", (Join-Path $project "Art\Blender\$normal"), "--picture", "Fence", "--size", "2048x1024")
    }
    if ($version) {
        $extra += @("--reuse-textures", $out)   # the map's own textures stay in Maps/<id>
        $out = Join-Path $out $version
    }
    if ($markers) { $extra += @("--markers", (Join-Path $PSScriptRoot "maps\$markers.json")) }
    # -Y: scripts inside the .blend do not run.
    & $blender -b -Y (Join-Path $project "Art\Blender\$blend") --python (Join-Path $PSScriptRoot "map_markers.py") `
        --python (Join-Path $PSScriptRoot "map_props.py") --python (Join-Path $PSScriptRoot "export_map_fbx.py") -- $out @extra 2>&1 |
        ForEach-Object { "$_" } | Select-String "Exported|map markers|Added models|Light copy|Split|Models:|not exported|found by name|turned|Missing|Error|Traceback" | ForEach-Object { $_.Line }
}
