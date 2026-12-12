using UnityEngine;
using TMPro;

public class HUD : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI currencyText;
    
    private readonly string[] suffixes =
    {
        "", "K", "M", "B", "T", "Qa", "Qi", "Sx", "Sp", "Oc", "No", "Dc", "Ud", "Dd", "Td", "Qad", "Qid", "Sxd", "Spd", "Ocd", "Nod", "Vg"
    };

    void Update()
    {
        double val = GameManager.Instance.save.currency;
        int index = 0;

        while (val >= 1000 && index < suffixes.Length - 1)
        {
            val /= 1000;
            index++;
        }

        currencyText.text = (val + suffixes[index]).ToString() + $" x{GameManager.Instance.currencyMultiplier:F1}";
    }
}