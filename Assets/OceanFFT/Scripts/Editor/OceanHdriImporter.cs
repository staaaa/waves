using UnityEditor;

namespace OceanFFT.Editor
{
    public class OceanHdriImporter : AssetPostprocessor
    {
        public const string HdriFolder = "Assets/OceanFFT/HDRIs";

        public override uint GetVersion() => 1;

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(HdriFolder + "/", System.StringComparison.OrdinalIgnoreCase))
                return;

            TextureImporter importer = (TextureImporter)assetImporter;
            TextureImporterSettings settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.textureShape = TextureImporterShape.TextureCube;
            settings.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
            settings.cubemapConvolution = TextureImporterCubemapConvolution.Specular;
            settings.seamlessCubemap = true;
            settings.mipmapEnabled = true;
            importer.SetTextureSettings(settings);
        }
    }
}
