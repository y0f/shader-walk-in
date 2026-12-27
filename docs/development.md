# Working on the converter

You need the .NET 9 SDK. Put `.glsl` files in `corpus/my-shaders`:

```sh
sh run.sh my-shaders    # writes the swapped shaders to out/my-shaders
dotnet src/Cli/bin/Release/net9.0/walkin.dll hlsl corpus/my-shaders out/my-shaders-hlsl    # converts shaders to HLSL
```

The website is in `web`. `dotnet publish web -c Release -o out/web` builds it, and any server for static files can serve `out/web/wwwroot`.

The pictures and measurements come from `prototype/render.mjs`. It needs Node.js and, for now, a fixed version of Playwright's headless Chromium on Windows. The test shaders are not included: `prototype/select.py` picks them from the files of [shadertoys-dataset](https://github.com/Vipitis/shadertoys-dataset).
