# Roundtable: instalador, releases e atualização

Status: aprovado na conversa em 19/12/2026.

## Por quê
Instalar e atualizar sem compilar à mão, e poder passar o app para outras pessoas.

## Objetivos
- O app passa a se chamar **Roundtable** em tudo que a pessoa vê. O código continua `Mesa.*`.
- PR: testes e instalador para baixar na página da execução. Commit na main: o mesmo, e publica uma release. Teste vermelho não publica nada.
- A primeira release é **1.0**; cada commit na main soma um: 1.1, 1.2...
- Instalador: escolhe "só para mim" (sem administrador) ou "todos os usuários"; caixa "abrir junto com o Windows", marcada; inglês e português.
- Atualizar por cima fecha janela e motor, devolvendo o som, e só então troca os arquivos.
- Uma aba aparece na janela quando há versão nova. Um clique baixa, confere o SHA-256, instala e reabre.
- Ajustes e início com o Windows vêm do Mesa na primeira abertura. Clipes antigos ficam em Vídeos\Mesa e continuam na lista.
- Cada programa capturado mostra seu círculo de som, além do círculo do canal.
- Ordem de prioridade dos microfones em Settings: o primeiro conectado vira o padrão do Windows. Nada muda até a pessoa ordenar, e o mudo acompanha a troca.
- Repositório público, para o app consultar as releases sem login.

## Fora do escopo
- Assinatura de código: o Windows pode avisar "editor desconhecido".
- Círculo nos programas fora da mesa: eles não são capturados.

## Seria um fracasso se
- Dois motores rodassem juntos, ou uma atualização deixasse programas mudos.
- Desinstalar apagasse clipes ou ajustes.

## Abordagens
1. **Inno Setup (escolhida).** Um arquivo, os dois modos de instalação, sem assinatura obrigatória.
2. MSI/WiX: mais trabalho para o mesmo resultado.
3. MSIX: exige certificado.

## Decisões de quem constrói
- Instala a pasta publicada, não o `.exe` único, que se descompactaria no temporário a cada versão.
- Para todos os usuários, o início fica em HKLM com `--signin`; quem desliga no app grava a recusa só para si.
- O instalador fecha o app com `Roundtable.exe --quit`, um evento do Windows ouvido pela janela e pelo motor.
- O Inno Setup vem de um pacote NuGet de versão fixa, e o ffmpeg é conferido pelo hash já anotado.
