import { IInputs, IOutputs } from "./generated/ManifestTypes";

/**
 * Lead Skor Gostergesi
 *
 * Sayisal bir alani duz metin kutusu yerine renkli ilerleme cubugu olarak gosterir.
 *
 * PCF YASAM DONGUSU - dort metot:
 *
 *   init()          Kontrol ilk olusturuldugunda bir kez calisir.
 *                   DOM elemanlarini burada kurarsin.
 *
 *   updateView()    Baglanan alanin degeri her degistiginde calisir.
 *                   Cok sik cagrilir; agir islem koymamak gerekir.
 *
 *   getOutputs()    Kontrol degeri degistirdiginde Dataverse bunu cagirir
 *                   ve donen degeri alana yazar.
 *
 *   destroy()       Kontrol ekrandan kaldirilirken calisir. Temizlik yeri.
 */
export class LeadScoreControl
    implements ComponentFramework.StandardControl<IInputs, IOutputs> {

    private _container: HTMLDivElement;
    private _notifyOutputChanged: () => void;
    private _currentValue: number;

    private _wrapper: HTMLDivElement;
    private _track: HTMLDivElement;
    private _fill: HTMLDivElement;
    private _label: HTMLSpanElement;

    public init(
        context: ComponentFramework.Context<IInputs>,
        notifyOutputChanged: () => void,
        state: ComponentFramework.Dictionary,
        container: HTMLDivElement
    ): void {
        this._container = container;
        this._notifyOutputChanged = notifyOutputChanged;
        this._currentValue = 0;

        this._wrapper = document.createElement("div");
        this._wrapper.className = "lsc-wrapper";

        this._track = document.createElement("div");
        this._track.className = "lsc-track";

        this._fill = document.createElement("div");
        this._fill.className = "lsc-fill";

        this._label = document.createElement("span");
        this._label.className = "lsc-label";

        this._track.appendChild(this._fill);
        this._wrapper.appendChild(this._track);
        this._wrapper.appendChild(this._label);
        this._container.appendChild(this._wrapper);
    }

    public updateView(context: ComponentFramework.Context<IInputs>): void {
        const ham = context.parameters.scoreValue.raw;
        const deger = ham === null || ham === undefined ? 0 : ham;

        const hamUst = context.parameters.maxValue.raw;
        const ustSinir = hamUst === null || hamUst === undefined || hamUst <= 0 ? 100 : hamUst;

        this._currentValue = deger;

        // 0-100 araligina sikistir; alan 150 girilse bile cubuk tasmaz.
        let yuzde = (deger / ustSinir) * 100;
        if (yuzde < 0) yuzde = 0;
        if (yuzde > 100) yuzde = 100;

        this._fill.style.width = yuzde + "%";
        this._fill.className = "lsc-fill " + this.renkSinifi(yuzde);
        this._label.textContent = deger + " / " + ustSinir;

        // Salt okunur formlarda kontrol de pasif gorunmeli.
        if (context.mode.isControlDisabled) {
            this._wrapper.classList.add("lsc-disabled");
        } else {
            this._wrapper.classList.remove("lsc-disabled");
        }
    }

    /**
     * Esik degerleri is kuralina gore belirlenir.
     * Gercek projede bunlar da manifest'ten input olarak alinabilir.
     */
    private renkSinifi(yuzde: number): string {
        if (yuzde < 40) return "lsc-dusuk";
        if (yuzde < 70) return "lsc-orta";
        return "lsc-yuksek";
    }

    public getOutputs(): IOutputs {
        return { scoreValue: this._currentValue };
    }

    public destroy(): void {
        this._container.innerHTML = "";
    }
}
