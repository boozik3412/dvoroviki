#if UNITY_EDITOR
#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Dvoroviki.R1.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dvoroviki.R1.Tests
{
    public sealed partial class UIReference24ChangedFlowCaptureTests
    {
        private IEnumerator CheckPolish38NavigationAndMaterials()
        {
            camera.Render();
            float selectedScale=(float)Member(hq,"TextScale");
            var ink=new Rect[4];var navRows=new List<object>();
            string[] expected={"Дом","Приключения","Игры","Друзья"};
            object legacy=LoadedType("Dvoroviki.Headquarters.Client.HeadquartersG3Layout").GetMethod("ForHome",BindingFlags.Public|BindingFlags.Static)!
                .Invoke(null,new object[]{Member(hq,"selectedLayout"),selectedScale,width,height,32,24})!;
            bool legacyGutterFailure=false;
            for(int i=0;i<4;i++)
            {
                Button button=HqButton("Nav"+i);Text label=button.GetComponentInChildren<Text>(true);
                RectTransform hit=(RectTransform)button.transform;Rect hitPixels=ScreenRect(hit);
                Assert.AreEqual(expected[i],label.text);Assert.AreEqual(Mathf.RoundToInt(12*selectedScale),label.fontSize);
                Assert.IsFalse(label.resizeTextForBestFit);Assert.AreEqual(Vector3.one,label.rectTransform.localScale);
                Assert.GreaterOrEqual(hit.rect.width,48);Assert.GreaterOrEqual(hit.rect.height,48);
                Assert.IsTrue(TryCaptionGlyphBounds(label,out ink[i],out int count) && count>4);
                Assert.IsTrue(ContainsBounds(hitPixels,ink[i],.5f),"All four actual post-effect captions must fit their own hit roots.");
                if(percent==150)
                {
                    Assert.GreaterOrEqual(hit.rect.width+.01f,label.preferredWidth+12f,"Selected18px text needs its real horizontal gutters.");
                    Assert.GreaterOrEqual(ink[i].xMin-hitPixels.xMin,4f,"Left painted ink gutter including effects.");
                    Assert.GreaterOrEqual(hitPixels.xMax-ink[i].xMax,4f,"Right painted ink gutter including effects.");
                }
                if(i>0)Assert.GreaterOrEqual(ink[i].xMin-ink[i-1].xMax,4f,"Neighbour captions must retain visible separation.");
                Rect prior=(Rect)Invoke(legacy,"NavigationButton",i)!;
                legacyGutterFailure |= percent==150 && prior.width<label.preferredWidth+12f;
                navRows.Add(new{button=button.name,label.text,label.fontSize,preferred_width=label.preferredWidth,
                    actual_root=RectangleReceipt(hitPixels),actual_ink=RectangleReceipt(ink[i]),legacy_width=prior.width,
                    left_gutter=ink[i].xMin-hitPixels.xMin,right_gutter=hitPixels.xMax-ink[i].xMax});
            }
            if(width==320 && percent==150)Assert.IsTrue(legacyGutterFailure,"The actual-font witness must expose old fixed allocation at320/150.");
            Assert.IsTrue((bool)Member(heroPreview!,"IsReady"));
            Component idle=(Component)Member(heroPreview!,"IdlePreview");object actor=Member(idle,"actor");object binding=Member(idle,"Binding");
            Array sourceMaterials=(Array)Member(binding,"bodyMaterials");Assert.AreEqual(25,sourceMaterials.Length);
            var materials=new List<object>();
            for(int mesh=0;mesh<sourceMaterials.Length;mesh++)
            {
                MeshRenderer renderer=(MeshRenderer)Invoke(actor,"BodyRenderer",mesh)!;
                Material[] source=(Material[])Member(sourceMaterials.GetValue(mesh)!,"slots");
                Material[] actual=renderer.sharedMaterials;Assert.AreEqual(source.Length,actual.Length);
                Assert.AreEqual(actual.Length,renderer.GetComponent<MeshFilter>().sharedMesh.subMeshCount);
                for(int slot=0;slot<actual.Length;slot++)
                {
                    Assert.AreEqual("Dvoroviki/ImpulseHome33DqPBR",actual[slot].shader.name);
                    Assert.AreSame(source[slot].GetTexture("_BaseMap"),actual[slot].GetTexture("_BaseMap"));
                    Assert.AreEqual(source[slot].GetColor("_BaseColor"),actual[slot].GetColor("_BaseColor"));
                    Assert.AreEqual(source[slot].GetFloat("_UseBaseMap"),actual[slot].GetFloat("_UseBaseMap"));
                    Color baseColor=actual[slot].GetColor("_BaseColor");
                    materials.Add(new{mesh,mesh_name=renderer.name,slot,source_material=source[slot].name,
                        actual_material=actual[slot].name,shader=actual[slot].shader.name,
                        texture=AssetDatabase.GetAssetPath(actual[slot].GetTexture("_BaseMap")),
                        use_base_map=actual[slot].GetFloat("_UseBaseMap"),base_color=new{r=baseColor.r,g=baseColor.g,b=baseColor.b,a=baseColor.a}});
                }
            }
            Assert.IsNotNull(((MeshRenderer)Invoke(actor,"BodyRenderer",0)!).sharedMaterials[0].GetTexture("_BaseMap"));
            WriteNew(Path.Combine(folder,"polish38-navigation-materials.json"),new{width,height,percent,nav=navRows,
                legacy_gutter_failure=legacyGutterFailure,hero_ready=true,presentation_mode=Member(heroPreview!,"PresentationMode"),
                actor_ordinal=Member(actor,"Ordinal"),package=Member(binding,"packageSha256"),materials,
                clothing_status="No garment payload in current body25 package; producer dependency retained, not recolored",device=false});
            // Existing callbacks, keyboard submit and ReducedEffects must survive relayout; no new listeners.
            Button[] navButtons=Enumerable.Range(0,4).Select(i=>HqButton("Nav"+i)).ToArray();
            var callbacks=navButtons.Select(x=>x.onClick).ToArray();
            bool reduced=(bool)Member(hq,"ReducedEffects");long careBefore=CareCount();
            try
            {
                Invoke(hq,"ConfigureReducedEffects",true);yield return Stable();
                for(int i=0;i<4;i++)Assert.AreSame(callbacks[i],navButtons[i].onClick);
                EventSystem.current.SetSelectedGameObject(navButtons[3].gameObject);
                ExecuteEvents.Execute(navButtons[3].gameObject,new BaseEventData(EventSystem.current),ExecuteEvents.submitHandler);
                yield return Stable();Assert.AreEqual(careBefore,CareCount());
                panel=root!.GetComponentsInChildren<R1Panel>(true).Single();
                Assert.IsTrue(panel.IsOpen);Assert.AreEqual("social",panel.CurrentPage);
                yield return CheckC08InputGroup(false);AssertOffline();
                panel.Close();yield return Stable();yield return CheckC08InputGroup(true);
                Assert.AreEqual(careBefore,CareCount());Assert.IsTrue((bool)Member(hq,"LayoutFits"));
                for(int i=0;i<4;i++)Assert.AreSame(callbacks[i],navButtons[i].onClick);
            }
            finally{Invoke(hq,"ConfigureReducedEffects",reduced);}
        }
    }
}
#endif
