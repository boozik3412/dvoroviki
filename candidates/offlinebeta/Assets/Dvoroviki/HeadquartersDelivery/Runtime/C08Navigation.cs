#nullable enable
using System;
using System.Collections;
using Dvoroviki.Headquarters.Client;
using UnityEngine;
using UnityEngine.UI;
namespace Dvoroviki.HeadquartersDelivery.Client
{
    public sealed class C08Navigation : MonoBehaviour
    {
        private Text? walkCaption;
#if DV_OFFLINE_NARROW_BETA
        private Text? offlineMenuCaption;
#endif
        private void LateUpdate()
        {
            // The retained HQ layout still writes its historical demo caption on resize.
#if DV_OFFLINE_NARROW_BETA
            if(walkCaption!=null&&walkCaption.text!="Занятия")walkCaption.text="Занятия";
            if(offlineMenuCaption!=null&&offlineMenuCaption.text!="Меню")offlineMenuCaption.text="Меню";
#else
            if(walkCaption!=null&&walkCaption.text!="Гулять")walkCaption.text="Гулять";
#endif
        }
        private IEnumerator Start()
        {
            var owner=GetComponent<HeadquartersDeliveryRoot>();
            while(owner!=null&&!owner.IsConfigured)yield return null;
            yield return null;
            var launcher=GetComponent<R1Launcher>();if(owner?.View==null||launcher==null)yield break;
            owner.View.ConfigureHomePresentation();
            void Bind(string name,string caption,Action action)
            {
                var button=transform.Find("HeadquartersB0Canvas/"+name).GetComponent<Button>();
                button.onClick.RemoveAllListeners();button.onClick.AddListener(()=>
                {
                    if (!button.IsInteractable() || !button.gameObject.activeInHierarchy) return;
                    owner.View.HandleBack();action();
                });
                var accessible=button.GetComponent<HeadquartersAccessibleName>();if(accessible!=null)accessible.Name=caption;
            }
            Bind("Route2","Истории",()=>launcher.Open("stories"));Bind("Route3","Задачи",()=>launcher.Open("puzzles"));
            Bind("Route1","Игры и тренировка",()=>launcher.Open("games"));Bind("Nav2","Игры",()=>launcher.Open("games"));
            Bind("Nav1","Истории",()=>launcher.Open("stories"));
#if DV_OFFLINE_NARROW_BETA
            Bind("Nav3","Занятия и выход",()=>launcher.Open("menu"));
            offlineMenuCaption=transform.Find("HeadquartersB0Canvas/Nav3").GetComponentInChildren<Text>(true);
            Bind("TeamButton","Занятия и выход",()=>launcher.Open("menu"));
            owner.View.BindSyntheticWalkRoute(_=>true,_=>launcher.Open("menu"),()=>true,_=>{});
#else
            Bind("Nav3","Сообщества и сеть",()=>launcher.Open("social"));
            Bind("TeamButton","Команда и занятия",()=>launcher.Open("menu"));
            owner.View.BindSyntheticWalkRoute(_=>true,_=>launcher.Open("walk-gate"),()=>true,_=>{});
#endif
            var walk=transform.Find("HeadquartersB0Canvas/Route0");
            walkCaption=walk.GetComponentInChildren<Text>(true);
#if DV_OFFLINE_NARROW_BETA
            walk.GetComponent<HeadquartersAccessibleName>().Name="Занятия и выход из игры";
#else
            walk.GetComponent<HeadquartersAccessibleName>().Name="Прогулка — доступность измеренных шагов";
#endif
        }
    }
}
