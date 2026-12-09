$libs = @(
    @{ Url = "https://unpkg.com/vue@3.4.21/dist/vue.global.js"; Dest = "vue/vue.global.js" },
    @{ Url = "https://cdn.jsdelivr.net/npm/vue3-sfc-loader/dist/vue3-sfc-loader.js"; Dest = "vue3-sfc-loader/vue3-sfc-loader.js" },
    @{ Url = "https://unpkg.com/react@18/umd/react.development.js"; Dest = "react/react.development.js" },
    @{ Url = "https://unpkg.com/react-dom@18/umd/react-dom.development.js"; Dest = "react/react-dom.development.js" },
    @{ Url = "https://unpkg.com/babel-standalone@6/babel.min.js"; Dest = "babel/babel.min.js" },
    @{ Url = "https://cdn.jsdelivr.net/npm/xe-utils"; Dest = "vxe-table/xe-utils.js" },
    @{ Url = "https://cdn.jsdelivr.net/npm/vxe-table@4.6.17/lib/style.css"; Dest = "vxe-table/style.css" },
    @{ Url = "https://cdn.jsdelivr.net/npm/vxe-table@4.6.17/lib/index.js"; Dest = "vxe-table/vxe-table.js" }
)

$baseDir = "D:\opc\ACLPlugins\ACLPlugins.Host\wwwroot\lib"

foreach ($lib in $libs) {
    $destPath = Join-Path $baseDir $lib.Dest
    $destDir = Split-Path $destPath
    
    if (-not (Test-Path $destDir)) {
        New-Item -ItemType Directory -Path $destDir -Force | Out-Null
    }
    
    Write-Host "Downloading $($lib.Url) to $destPath"
    Invoke-WebRequest -Uri $lib.Url -OutFile $destPath
}

Write-Host "All libraries downloaded."
