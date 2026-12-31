# Re-exports every weapon model from Art/Blender to the game (needs Blender 5.2).
#   powershell -ExecutionPolicy Bypass -File Tools/export_models.ps1
# Add a line here for each new model. --roles says which objects are the weapon's body (Main) and grip/stock
# (Grip); every other object is a Detail. --copy-textures makes the model's own textures its default look.
$project = Split-Path $PSScriptRoot -Parent
$blender = "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe"
$models = @(
    # Default models of the weapons (Assets/Resources/Models/<weapon name>/model.fbx)
    @("Glock18.blend", "Assets/Resources/Models/Glock-18/model.fbx", "--roles", "Main=Cube.001,Cube.008;Grip=Cube.005", "--copy-textures"),
    # The USP's muffler (since 1.22.10) is a file of its own (Tools/make_usp_muffler.py); USP.blend stays as it is
    @("USP.blend", "Assets/Resources/Models/USP/model.fbx", "--roles", "Main=Cube.002,Cube.003;Grip=Cube.006", "--add", "USP_Muffler.blend=Muffler,Muffler Cap", "--copy-textures"),
    @("Tec9.blend", "Assets/Resources/Models/TEC-DC9/model.fbx", "--roles", "Main=Cube.002;Grip=Cube", "--copy-textures"),
    @("m1911.blend", "Assets/Resources/Models/M1911/model.fbx", "--roles", "Main=Cube.002;Grip=Cube", "--copy-textures"),
    @("mp5.blend", "Assets/Resources/Models/MP5/model.fbx", "--roles", "Main=Cube.006,Cube.003,Cube.005;Grip=Cube.008,Cube.004", "--copy-textures"),
    @("M4A1.blend", "Assets/Resources/Models/M4A1/model.fbx", "--roles", "Main=Cube.002,Cube.001;Grip=Cube.006,Cube.008", "--copy-textures"),
    @("ak47.blend", "Assets/Resources/Models/AK-47/model.fbx", "--roles", "Main=Cube.003,Cylinder.001;Grip=Cube.001,Cube.002,Cube.004", "--copy-textures"),
    @("AWP.blend", "Assets/Resources/Models/AWP/model.fbx", "--roles", "Main=Cube.001,Cube.008,Cube.003,Cube.005;Grip=Cube.012,Cube.006,Cube.007", "--copy-textures"),
    @("digle.blend", "Assets/Resources/Models/Desert Eagle/model.fbx", "--roles", "Main=Cube.007,Cube.001;Grip=Cube.003,Cube.004", "--copy-textures"),
    @("pumpshotgun.blend", "Assets/Resources/Models/Pump Shotgun/model.fbx", "--roles", "Main=Cube.002,Cylinder,Cylinder.001;Grip=Cube.010,Cube.001,Cube.004", "--copy-textures"),
    @("Usi.blend", "Assets/Resources/Models/Uzi/model.fbx", "--roles", "Main=Cube.002;Grip=Cube", "--copy-textures"),
    @("SVD.blend", "Assets/Resources/Models/SVD/model.fbx", "--roles", "Main=Cube,Cube.004,Cube.009;Grip=Cube.001,Cube.002,Cube.003,Cube.014", "--copy-textures"),
    # The RPG-7 (since 1.21): only the tube is Main and no part is Grip, so the warhead points forward by itself
    @("RPG.blend", "Assets/Resources/Models/RPG/model.fbx", "--roles", "Main=Cylinder", "--copy-textures"),
    # Skins that bring their own model (Assets/Resources/Skins/<weapon name>/<skin name>/model.fbx)
    @("nogektestskin.blend", "Assets/Resources/Skins/Knife/nogektestskin/model.fbx"),
    @("nogenkerambit.blend", "Assets/Resources/Skins/Knife/karambit/model.fbx", "--roles", "Blade=Cube.008;Grip=Cube.001"),
    @("digle.blend", "Assets/Resources/Skins/Desert Eagle/digle/model.fbx"),
    @("AWPOLD.blend", "Assets/Resources/Skins/AWP/AWPOLD/model.fbx", "--roles", "Main=Cube.001", "--copy-textures"),
    # The RPG's Web skin and the net it fires (projectile.fbx: what the skin shoots instead of the rocket)
    @("rpg_web_launcher.blend", "Assets/Resources/Skins/RPG/Web/model.fbx", "--roles", "Main=RPG_Web_tube,RPG_Web_black;Grip=RPG_Web_wood", "--copy-textures"),
    @("rpg_web_net.blend", "Assets/Resources/Skins/RPG/Web/projectile.fbx", "--copy-textures"),
    @("RPG_Birthday.blend", "Assets/Resources/Skins/RPG/Birthday/model.fbx", "--roles", "Main=BDay_tube;Grip=BDay_grip;Loaded=BDay_coin", "--copy-textures"),   # made by make_birthday_rpg.py; Loaded: gone once fired
    @("RPG_Bitcoin.blend", "Assets/Resources/Skins/RPG/Birthday/projectile.fbx", "--copy-textures"),
    # The classic knife (the knife's default model since 1.20) and the Halloween skins, made on another computer (their pictures were in a folder "текстури"):
    # "--stand-ins" exports a copy whose pictures are found by name in Art/Textures, and any picture still missing is
    # a plain colour (Tools/stand_in_textures.py).
    @("ak47hellovin.blend", "Assets/Resources/Skins/AK-47/Halloween/model.fbx", "--roles", "Main=Cube.003,Cube.004;Grip=Cube.001,Cube.005", "--copy-textures", "--stand-ins"),
    @("M4A1hellovin.blend", "Assets/Resources/Skins/M4A1/Halloween/model.fbx", "--roles", "Main=Cube.002,Cube.001;Grip=Cube.008,Cube.006", "--copy-textures", "--stand-ins"),
    @("klasiknogen.blend", "Assets/Resources/Models/Knife/model.fbx", "--roles", "Blade=Cube.001;Grip=Cube.002", "--copy-textures", "--stand-ins"),
    @("hellovinklasiknogen.blend", "Assets/Resources/Skins/Knife/Classic Halloween/model.fbx", "--roles", "Blade=Cube.001;Grip=Cube.002", "--copy-textures", "--stand-ins"),
    # The Ice M4A1 (since 1.22.7, from the Ice case): the M4A1's own parts in ice plus a crown of ice, so it keeps
    # the M4A1's roles and wears its own colours and ice texture
    @("M4A1_Ice.blend", "Assets/Resources/Skins/M4A1/Ice/model.fbx", "--roles", "Main=Cube.002,Cube.001;Grip=Cube.006,Cube.008", "--copy-textures"),
    # The Whiteout skins (since 1.22.8, from the White box): the weapons' own parts in pearl white with black
    # furniture and printed marks (the .blend files are made by Tools/make_whiteout_skins.py from the weapons' own
    # .blend), so they keep each weapon's roles; each brings its picture packed in its .blend
    @("M4A1_Whiteout.blend", "Assets/Resources/Skins/M4A1/Whiteout/model.fbx", "--roles", "Main=Cube.002,Cube.001;Grip=Cube.006,Cube.008", "--copy-textures"),
    @("digle_Whiteout.blend", "Assets/Resources/Skins/Desert Eagle/Whiteout/model.fbx", "--roles", "Main=Cube.007,Cube.001;Grip=Cube.003,Cube.004", "--copy-textures"),
    @("USP_Whiteout.blend", "Assets/Resources/Skins/USP/Whiteout/model.fbx", "--roles", "Main=Cube.002,Cube.003;Grip=Cube.006;Muffler=Muffler;Muffler Cap=Muffler Cap", "--copy-textures"),
    @("AWP_Whiteout.blend", "Assets/Resources/Skins/AWP/Whiteout/model.fbx", "--roles", "Main=Cube.001,Cube.008,Cube.003,Cube.005;Grip=Cube.012,Cube.006,Cube.007", "--copy-textures"),
    # The Porcelain and Riptide AK-47s (since 1.22.8, from the White box and the LS box): the AK-47's own parts with
    # a painted picture (Tools/make_ak_skins.py), so they keep the AK-47's roles
    @("AK47_Porcelain.blend", "Assets/Resources/Skins/AK-47/Porcelain/model.fbx", "--roles", "Main=Cube.003,Cylinder.001;Grip=Cube.001,Cube.002,Cube.004", "--copy-textures"),
    @("AK47_Riptide.blend", "Assets/Resources/Skins/AK-47/Riptide/model.fbx", "--roles", "Main=Cube.003,Cylinder.001;Grip=Cube.001,Cube.002,Cube.004", "--copy-textures"),
    # The shop's 1.22.8 skins: the weapons' own parts painted with a picture (Tools/make_pattern_skins.py), so they
    # keep each weapon's roles
    @("MP5_IndigoPaisley.blend", "Assets/Resources/Skins/MP5/Indigo Paisley/model.fbx", "--roles", "Main=Cube.006,Cube.003,Cube.005;Grip=Cube.008,Cube.004", "--copy-textures"),
    @("USP_InkRiot.blend", "Assets/Resources/Skins/USP/Ink Riot/model.fbx", "--roles", "Main=Cube.002,Cube.003;Grip=Cube.006;Muffler=Muffler;Muffler Cap=Muffler Cap", "--copy-textures"),
    @("Glock18_DeepContour.blend", "Assets/Resources/Skins/Glock-18/Deep Contour/model.fbx", "--roles", "Main=Cube.001,Cube.008;Grip=Cube.005", "--copy-textures"),
    @("Glock18_Synthwave.blend", "Assets/Resources/Skins/Glock-18/Synthwave/model.fbx", "--roles", "Main=Cube.001,Cube.008;Grip=Cube.005", "--copy-textures"),
    # The Knife box's Bayonet and Kukri (since 1.22.8): low-poly knives made by Tools/make_new_knives.py
    @("Bayonet.blend", "Assets/Resources/Skins/Knife/Bayonet/model.fbx", "--roles", "Blade=Blade;Grip=Grip", "--copy-textures"),
    @("Kukri.blend", "Assets/Resources/Skins/Knife/Kukri/model.fbx", "--roles", "Blade=Blade;Grip=Grip", "--copy-textures")
)
foreach ($model in $models) {
    $blend = Join-Path $project "Art\Blender\$($model[0])"
    $output = Join-Path $project $model[1]
    $extra = @($model | Select-Object -Skip 2 | Where-Object { $_ -ne "--stand-ins" })
    if ($model -contains "--stand-ins") {
        $copies = Join-Path $project "Logs\export-copies"
        New-Item -ItemType Directory -Force $copies | Out-Null
        $copy = Join-Path $copies $model[0]
        & $blender -b -Y $blend --python (Join-Path $PSScriptRoot "stand_in_textures.py") -- $copy 2>&1 |
            ForEach-Object { "$_" } | Select-String "stand-ins" | ForEach-Object { $_.Line }
        $blend = $copy
    }
    & $blender -b -Y $blend --python (Join-Path $PSScriptRoot "export_gun_fbx.py") -- $output @extra 2>&1 |
        ForEach-Object { "$_" } | Select-String "Exported|Wrote parts|Error|Traceback" | ForEach-Object { $_.Line }
}
