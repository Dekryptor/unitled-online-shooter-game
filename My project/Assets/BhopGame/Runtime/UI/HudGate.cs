using UnityEngine.SceneManagement;

namespace BhopGame.UI
{
    /// <summary>
    /// "HUD su an cizilmeli mi?" sorusunun TEK cevabi.
    ///
    /// HUD prefab'i <c>DontDestroyOnLoad</c>: bir kez kurulunca sahneler arasi yasar.
    /// Bu dogru bir tercih (harita degisince HUD yeniden kurulmasin) ama ana menuye
    /// donuldugunde kimse onu susturmuyordu. Sonucu kullanicinin gordugu sey:
    /// **menunun ortasinda asili kalan nisangah**, ve onun yaninda gorunmeyen ama
    /// calismaya devam eden can bari, skor tablosu (TAB), kill feed ve ESC menusu.
    ///
    /// Sahne adina bakmak yetmiyor: ag koptugunda bir kare boyunca hala haritadayiz.
    /// Bu yuzden iki kosul birden araniyor — menu sahnesinde DEGILIZ ve harita akisi
    /// gercekten bir haritada.
    /// </summary>
    public static class HudGate
    {
        /// <summary>Oyun icinde miyiz? HUD yalnizca bu true iken cizilir.</summary>
        public static bool InGame
        {
            get
            {
                string active = SceneManager.GetActiveScene().name;
                if (active == Net.BhopNetworkManager.MainMenuScene) return false;

                // Harita akisi yoksa (bootstrap'siz test sahnesi) engelleme —
                // orada HUD'un gorunmesi isteniyor.
                var flow = Maps.MapFlowController.Instance;
                return flow == null || flow.InRotationScene;
            }
        }
    }
}
