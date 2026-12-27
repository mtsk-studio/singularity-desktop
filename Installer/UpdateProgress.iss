procedure ShowUpdateProgress();
var logo: TBitmapImage; title, subtitle, footer: TNewStaticText;
begin
  if ProgressWindow <> nil then exit;
  ProgressWindow := CreateCustomForm(540, 270, False, False);
  ProgressWindow.Caption := 'Singularity Interactive Desktop | Update';
  ProgressWindow.BorderStyle := bsDialog;
  ProgressWindow.BorderIcons := [];
  ProgressWindow.Position := poScreenCenter;
  ExtractTemporaryFile('wizard-mark.png');
  logo := TBitmapImage.Create(ProgressWindow);
  logo.Parent := ProgressWindow; logo.SetBounds(ScaleX(24), ScaleY(22), ScaleX(64), ScaleY(64));
  logo.PngImage.LoadFromFile(ExpandConstant('{tmp}\wizard-mark.png'));
  logo.Stretch := True;
  title := TNewStaticText.Create(ProgressWindow); title.Parent := ProgressWindow;
  title.SetBounds(ScaleX(104), ScaleY(23), ScaleX(410), ScaleY(30)); title.Font.Size := 15;
  title.Font.Style := [fsBold]; title.Caption := 'Singularity Interactive Desktop';
  subtitle := TNewStaticText.Create(ProgressWindow); subtitle.Parent := ProgressWindow;
  subtitle.SetBounds(ScaleX(106), ScaleY(52), ScaleX(410), ScaleY(22));
  subtitle.Caption := 'Version {#AppVersion}  |  MTSK Studio';
  ProgressStage := TNewStaticText.Create(ProgressWindow); ProgressStage.Parent := ProgressWindow;
  ProgressStage.SetBounds(ScaleX(26), ScaleY(96), ScaleX(485), ScaleY(24));
  ProgressStage.Font.Style := [fsBold]; ProgressStage.Caption := 'Preparing update';
  ProgressDetail := TNewStaticText.Create(ProgressWindow); ProgressDetail.Parent := ProgressWindow;
  ProgressDetail.AutoSize := False; ProgressDetail.WordWrap := True;
  ProgressDetail.SetBounds(ScaleX(26), ScaleY(122), ScaleX(487), ScaleY(40));
  ProgressDetail.Caption := 'Your settings will be preserved.';
  ProgressTrack := TPanel.Create(ProgressWindow); ProgressTrack.Parent := ProgressWindow;
  ProgressTrack.StyleElements := []; ProgressTrack.BevelOuter := bvNone;
  ProgressTrack.Color := StrToColor('#3b3d42');
  ProgressTrack.SetBounds(ScaleX(26), ScaleY(174), ScaleX(488), ScaleY(8));
  ProgressFill := TPanel.Create(ProgressWindow); ProgressFill.Parent := ProgressTrack;
  ProgressFill.StyleElements := []; ProgressFill.BevelOuter := bvNone;
  ProgressFill.Color := StrToColor('#d4ac68');
  ProgressFill.SetBounds(0, 0, 0, ProgressTrack.Height);
  ProgressPercent := TNewStaticText.Create(ProgressWindow); ProgressPercent.Parent := ProgressWindow;
  ProgressPercent.SetBounds(ScaleX(26), ScaleY(192), ScaleX(485), ScaleY(19));
  ProgressPercent.Caption := 'Preparing';
  footer := TNewStaticText.Create(ProgressWindow); footer.Parent := ProgressWindow;
  footer.SetBounds(ScaleX(26), ScaleY(218), ScaleX(490), ScaleY(18));
  footer.Caption := 'Singularity will restart automatically.';
  ProgressWindow.Show;
  ProgressWindow.Update;
end;
procedure UpdateStage(const title, detail: String; percent: Integer);
begin
  if ProgressWindow <> nil then begin
    ProgressStage.Caption := title; ProgressDetail.Caption := detail;
    if percent >= 0 then begin
      ProgressFill.Width := (ProgressTrack.Width * percent) div 100;
      ProgressPercent.Caption := IntToStr(percent) + '%';
    end else begin
      ProgressFill.Width := 0; ProgressPercent.Caption := 'Preparing';
    end;
    ProgressWindow.Update;
  end;
  Log('Update stage: ' + title);
end;
procedure CurInstallProgressChanged(CurProgress, MaxProgress: Integer);
var percent: Integer;
begin
  if (ProgressWindow <> nil) and (MaxProgress > 0) then begin
    percent := (CurProgress * 100) div MaxProgress;
    ProgressFill.Width := (ProgressTrack.Width * percent) div 100;
    ProgressPercent.Caption := IntToStr(percent) + '%';
    ProgressWindow.Update;
  end;
end;
