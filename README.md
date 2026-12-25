# ZanFocus

ZanFocus 是給《Final Fantasy XIV》PvP 武士使用的 Dalamud 插件。啟用後，會比較可用的斬鐵劍落點，優先選擇能涵蓋最多自身「崩破」目標的位置。自動施放預設關閉。

## 安裝與設定

1. 在 Dalamud 的第三方插件庫加入 [WayneXXDD 插件清單](https://raw.githubusercontent.com/WayneXXDD/DalamudPlugins/main/pluginmaster.json)。已加入者可直接搜尋 `ZanFocus`。
2. 安裝後輸入 `/zanfocus` 開啟設定。從舊版更新時沿用原本的設定。
3. 有使用 PvPAuto 時，先關閉它的武士斬鐵劍模組。若偵測到衝突，或無法確認已載入的 PvPAuto 是否關閉該模組，ZanFocus 會暫停。
4. 確認選項後再勾選「自動施放斬鐵劍」。只在 PvP 任務中的武士身上生效。

| 設定 | 預設 | 作用 |
| --- | --- | --- |
| 最低自身崩破人數 | 2 | 可調整為 1 至 8 人。滿足門檻且技能可用時，立即嘗試施放。 |
| 允許無自身崩破的敵人作為落點 | 開啟 | 可選擇沒有自己崩破的敵人作為中心，該敵人本身不計入門檻。 |
| 排除已知保護與無敵狀態 | 開啟 | 略過具有已知保護狀態的敵人。 |
| 斬鐵劍後自動嘗試猛擊 | 開啟 | 只在本插件送出斬鐵劍後，對原範圍內仍可攻擊且生命比例最低的敵人嘗試一次。 |
| 記錄選人與施放判定 | 開啟 | 在 Dalamud 日誌搜尋 `[Zan]` 查看預估人數和技能受理結果。 |

落點以 5y 半徑估算。若可涵蓋的自身崩破人數相同，優先考慮自身崩破目標、範圍總人數、距離，再以目標 ID 穩定排序。技能距離、視線及能否施放由遊戲判定，預估人數不保證實際命中或擊殺。

## 本機編譯與測試

使用 Windows x64、PowerShell 7、.NET 10 SDK 與 Dalamud API 15 組件。將 `-DalamudDir` 指向含 `Dalamud.dll` 的資料夾。

```powershell
.\Verify.ps1 -DalamudDir "$env:APPDATA\XIVLauncher\addon\Hooks\dev"
```

驗證包含選人規則、範圍邊界、模擬出刀和猛擊、套件載入、設定沿用和衝突檢查。測試使用模擬服務，不會操作遊戲。編譯產物為 `src/bin/Release/net10.0-windows/ZanFocus.dll`，搭配專案根目錄的 `ZanFocus.json` 發布。


## 發布與更新

推送至 `main` 會啟動 GitHub Actions，也能在 Actions 裡選擇 **Build and publish** 手動重跑。發行新版時需同步提高專案的 `Version` 及插件 JSON 的 `AssemblyVersion`。若 DLL 變更但版本號未變，或嘗試降版，工作流程會停止發布。

通過編譯、離線測試及安裝包核對後，工作流程會一起更新 `plugin-repo` 分支內的安裝包、`build-manifest.json` 與 `validation-report.json`。主插件庫 [DalamudPlugins](https://github.com/WayneXXDD/DalamudPlugins) 定時同步，使用者只需訂閱原本的清單。
