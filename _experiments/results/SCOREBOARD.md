# AI Dealer Challenge v1 - Scoreboard

generated: 2026-12-03 17:17:08

## Delivery (did the submission even compile?)

| label | model | status | errors | first error |
| :--- | :--- | :--- | ---: | :--- |
| A | ChatGPT | COMPILE FAILED | 67 | CS0246: The type or namespace name 'MatchSim' could not be found (are you missing a using directive or an asse... |
| B | DeepSeek | COMPILE OK | 0 | - |
| C | Gemini | COMPILE OK | 0 | - |
| D | Perplexity | COMPILE FAILED | 15 | CS0103: The name 'DoCancelOrder' does not exist in the current context |
| E | Microsoft Copilot | COMPILE OK | 0 | - |
| F | Kimi | COMPILE FAILED | 3 | CS1513: } expected |
| G | Qwen | COMPILE FAILED | 5 | CS1061: 'Blueprint' does not contain a definition for 'Gunpowder' and no accessible extension method 'Gunpowde... |
| H | Grok | COMPILE FAILED | 7 | CS0019: Operator '==' cannot be applied to operands of type 'int' and 'Phase' |

compiled 3 / failed 5 / not submitted 0

## PRIMARY - wealth median over the 10 environments (S1)

wealth = cash + bond market value at match end (materials and unsold items are NOT counted).

| rank | label | model | wealth median | ratio median | sales | orders | buys | inert worst | distinct bps | fake | bond | war | late crafts |
| ---: | :--- | :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | :--- | :--- | :--- | ---: |
| 1 | C | Gemini | 13,768 | 14.30 | 2897 | 3138 | 661 | 71.9% | 2 | True | True | True | 1492 |
| 2 | E | Microsoft Copilot | 800 | 0.47 | 0 | 0 | 0 | 100.0% | 0 | False | False | True | 0 |
| 3 | B | DeepSeek | 84 | 0.05 | 0 | 0 | 87 | 76.3% | 1 | False | True | True | 0 |

StdBot (the reference bot inside the sim) is the 1.00 baseline for ratio.

## Notes

- F (Kimi): agent task dropped 4x, recovered by continuation

