using System.IO;
using UnityEditor;

namespace InnerFrame.CafeTerrace.EditorTools
{
    sealed class CT_CrowdImport : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/CafeTerrace/Crowd/")) return;
            var model = (ModelImporter)assetImporter;
            model.animationType = ModelImporterAnimationType.Human;
            model.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            model.materialImportMode = ModelImporterMaterialImportMode.None;
            model.importLights = model.importCameras = false;
            var name = Path.GetFileNameWithoutExtension(assetPath);
            model.importAnimation = name == "Waiter" || name == "Walking" || name == "SittingIdle";

        }
    }
}
