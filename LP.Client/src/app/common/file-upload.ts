import { Component, ViewEncapsulation, EventEmitter, Inject, Output, ElementRef, ViewChild } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { NgxFileDropEntry, FileSystemFileEntry, NgxFileDropModule } from 'ngx-file-drop';
import { finalize } from 'rxjs/operators';
import { API_BASE_URL } from './../app.config'; //'../../main';

@Component({
  selector: 'file-upload',
  standalone: true,
  imports: [NgxFileDropModule],
  styleUrls: ['./file-upload.component.css'],
  templateUrl: './file-upload.component.html',
  encapsulation: ViewEncapsulation.None
})
export class FileUploadComponent {
  public files: NgxFileDropEntry[] = [];
  @Output() fileUploaded = new EventEmitter<any>();
  @ViewChild('fileInput') fileInput!: ElementRef<HTMLInputElement>;

  /** Показывать ли круговую анимацию ожидания (загрузка одного или нескольких фото). */
  isUploading = false;
  private uploadsInProgress = 0;

  constructor(
    private http: HttpClient,
    @Inject(API_BASE_URL) private base: string) {
    //console.log(base);    
  }

  dropped(files: NgxFileDropEntry[]) {
    this.files = files;
    for (const droppedFile of files) {
      if (droppedFile.fileEntry.isFile) {
        const fileEntry = droppedFile.fileEntry as FileSystemFileEntry;
        fileEntry.file((file: File) => {
          console.log(droppedFile.relativePath, file);
          // Upload file here
          this.uploadFile(file);
        });
      }
    }
  }

  uploadFile(file: File): void {
    const formData = new FormData();
    formData.append('file', file, file.name);

    // Учитываем каждый файл отдельно: при загрузке нескольких фото
    // анимация должна исчезнуть только после завершения последнего.
    this.uploadsInProgress++;
    this.isUploading = true;

    const upload$ = this.http.post<{ userId: string; id: string }>(this.base + "/Photos/add", formData, { withCredentials: true });

    upload$
      .pipe(finalize(() => this.finishUpload()))
      .subscribe({
        next: result => this.fileUploaded.emit(result),
        error: error => console.error('Не удалось загрузить фото', error)
      });
  }

  private finishUpload(): void {
    this.uploadsInProgress = Math.max(0, this.uploadsInProgress - 1);
    if (this.uploadsInProgress === 0) {
      this.isUploading = false;
    }
  }

  onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    if (input.files && input.files.length > 0) {
      const file = input.files[0];
      this.uploadFile(file);
      // Сбрасываем значение, чтобы можно было выбрать тот же файл снова
      input.value = '';
    }
  }

  openFileDialog(): void {
    this.fileInput.nativeElement.click();
  }
}
