using System.IO;
using System.Text;

namespace FM24Assistant.Services;

/// <summary>
/// Generates realistic FM24 Ctrl+P HTML match export files for instant Phase 1 pipeline testing.
/// </summary>
public static class SampleHtmlGenerator
{
    public static string WriteSampleMatchHtml(string targetFolder)
    {
        Directory.CreateDirectory(targetFolder);
        var fileName = $"FM24_Match_{DateTime.Now:yyyyMMdd_HHmmss}.html";
        var fullPath = Path.Combine(targetFolder, fileName);

        var html = $$"""
<!DOCTYPE html>
<html lang="ko">
<head>
  <meta charset="UTF-8" />
  <meta name="fm-opponent-club" content="Manchester City" />
  <meta name="fm-opponent-manager" content="Pep Guardiola" />
  <meta name="fm-venue" content="Home" />
  <meta name="fm-date" content="{{DateTime.Now:yyyy-MM-dd}}" />
  <title>FC Seoul vs Manchester City 2 - 1</title>
</head>
<body>
  <h2>FC Seoul vs Manchester City 2 - 1 ({{DateTime.Now:yyyy-MM-dd}})</h2>
  <p>xG: 1.94 - 1.18 | 점유율: 47.5%</p>

  <h3>우리 팀 선수 스탯</h3>
  <table>
    <tr>
      <th>이름</th><th>포지션</th><th>출전시간</th><th>평점</th><th>골</th><th>도움</th><th>xG</th><th>키패스</th><th>태클 성공률</th><th>공중볼 성공률</th>
    </tr>
    <tr><td>손흥민</td><td>AML</td><td>90</td><td>8.1</td><td>1</td><td>1</td><td>0.68</td><td>4</td><td>75%</td><td>40%</td></tr>
    <tr><td>이강인</td><td>AMR</td><td>82</td><td>7.9</td><td>0</td><td>1</td><td>0.31</td><td>6</td><td>80%</td><td>25%</td></tr>
    <tr><td>오현규</td><td>ST</td><td>90</td><td>7.6</td><td>1</td><td>0</td><td>0.72</td><td>1</td><td>50%</td><td>62%</td></tr>
    <tr><td>황인범</td><td>MC</td><td>90</td><td>7.3</td><td>0</td><td>0</td><td>0.14</td><td>3</td><td>83%</td><td>55%</td></tr>
    <tr><td>김민재</td><td>DC</td><td>90</td><td>7.5</td><td>0</td><td>0</td><td>0.09</td><td>0</td><td>91%</td><td>84%</td></tr>
  </table>

  <h3>상대 팀 선수 스탯</h3>
  <table>
    <tr>
      <th>Name</th><th>Pos</th><th>Mins</th><th>Rat</th><th>Gls</th><th>Ast</th><th>xG</th><th>KP</th><th>Tck R</th><th>Hdr %</th>
    </tr>
    <tr><td>Erling Haaland</td><td>ST</td><td>90</td><td>7.2</td><td>1</td><td>0</td><td>0.74</td><td>1</td><td>50%</td><td>71%</td></tr>
    <tr><td>Phil Foden</td><td>AMR</td><td>90</td><td>7.0</td><td>0</td><td>1</td><td>0.22</td><td>4</td><td>67%</td><td>33%</td></tr>
    <tr><td>Rodri</td><td>DM</td><td>90</td><td>7.1</td><td>0</td><td>0</td><td>0.12</td><td>2</td><td>86%</td><td>75%</td></tr>
    <tr><td>Josko Gvardiol</td><td>DL</td><td>78</td><td>6.2</td><td>0</td><td>0</td><td>0.05</td><td>0</td><td>54%</td><td>58%</td></tr>
    <tr><td>Ruben Dias</td><td>DC</td><td>90</td><td>6.6</td><td>0</td><td>0</td><td>0.05</td><td>0</td><td>75%</td><td>78%</td></tr>
  </table>
</body>
</html>
""";

        File.WriteAllText(fullPath, html, new UTF8Encoding(false));
        return fullPath;
    }

    public static string WriteSampleSquadHtml(string targetFolder)
    {
        Directory.CreateDirectory(targetFolder);
        var fileName = $"FM24_Squad_{DateTime.Now:yyyyMMdd_HHmmss}.html";
        var fullPath = Path.Combine(targetFolder, fileName);

        var html = """
<!DOCTYPE html>
<html lang="ko">
<head>
  <meta charset="UTF-8" />
  <title>FC Seoul Squad Export</title>
</head>
<body>
  <table>
    <tr>
      <th>Name</th><th>Pos</th><th>Role</th><th>Con</th><th>Shp</th><th>Mor</th>
      <th>Pac</th><th>Acc</th><th>Sta</th><th>Jum</th><th>Dri</th><th>Cmp</th><th>Tea</th>
      <th>Ref</th><th>Agi</th><th>1v1</th><th>Aer</th><th>Traits</th>
    </tr>
    <tr>
      <td>손흥민</td><td>AML</td><td>IF-A</td><td>96%</td><td>95%</td><td>Superb</td>
      <td>17</td><td>17</td><td>15</td><td>12</td><td>16</td><td>17</td><td>15</td>
      <td>2</td><td>16</td><td>2</td><td>2</td><td>Cuts Inside, Places Shots</td>
    </tr>
    <tr>
      <td>이강인</td><td>AMR</td><td>IW-A</td><td>94%</td><td>92%</td><td>Very Good</td>
      <td>15</td><td>16</td><td>15</td><td>8</td><td>18</td><td>16</td><td>11</td>
      <td>2</td><td>18</td><td>2</td><td>2</td><td>Hugs Line, Crosses Early</td>
    </tr>
    <tr>
      <td>오현규</td><td>ST</td><td>AF-A</td><td>95%</td><td>90%</td><td>Good</td>
      <td>16</td><td>16</td><td>15</td><td>14</td><td>14</td><td>13</td><td>11</td>
      <td>2</td><td>15</td><td>2</td><td>2</td><td>Comes Deep To Get Ball, Makes Runs In Behind</td>
    </tr>
    <tr>
      <td>박용우</td><td>DM</td><td>Anchor</td><td>92%</td><td>88%</td><td>Good</td>
      <td>12</td><td>12</td><td>14</td><td>15</td><td>10</td><td>11</td><td>12</td>
      <td>2</td><td>11</td><td>2</td><td>2</td><td>Gets Forward Whenever Possible, Dwells On Ball</td>
    </tr>
    <tr>
      <td>설영우</td><td>DL</td><td>WB-A</td><td>74%</td><td>85%</td><td>Okay</td>
      <td>14</td><td>14</td><td>15</td><td>11</td><td>13</td><td>12</td><td>13</td>
      <td>2</td><td>13</td><td>2</td><td>2</td><td>Stays Back At All Times, Dives Into Tackles</td>
    </tr>
    <tr>
      <td>김민재</td><td>DC</td><td>BPD-D</td><td>97%</td><td>96%</td><td>Superb</td>
      <td>16</td><td>15</td><td>16</td><td>17</td><td>10</td><td>10</td><td>14</td>
      <td>2</td><td>13</td><td>2</td><td>2</td><td>Tries To Play Way Out Of Trouble</td>
    </tr>
    <tr>
      <td>조현우</td><td>GK</td><td>SK-S</td><td>98%</td><td>94%</td><td>Very Good</td>
      <td>11</td><td>11</td><td>12</td><td>14</td><td>5</td><td>13</td><td>13</td>
      <td>17</td><td>16</td><td>15</td><td>14</td><td>-</td>
    </tr>
  </table>
</body>
</html>
""";

        File.WriteAllText(fullPath, html, new UTF8Encoding(false));
        return fullPath;
    }
}
