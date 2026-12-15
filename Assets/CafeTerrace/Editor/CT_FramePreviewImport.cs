using UnityEditor;
public class CT_FramePreviewImport : AssetPostprocessor {
    void OnPreprocessTexture() {
        if(assetPath != "Assets/FramePreview/Base.jpg") return;
        var imp=(TextureImporter)assetImporter;
        imp.maxTextureSize=4096;
        imp.textureCompression=TextureImporterCompression.Uncompressed;
        imp.anisoLevel=8;
    }
}
