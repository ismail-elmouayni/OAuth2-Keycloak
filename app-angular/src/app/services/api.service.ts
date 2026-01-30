import  { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';   

export interface BackendUserProfile {
    name : string;
    email : string;
    roles : string[];
    groups : string[];
    organization : string  | null;
}

@Injectable({providedIn: 'root'})
export class ApiService {
  private readonly apiUrl = environment.apiUrl;
  constructor(private http: HttpClient) { }

  getUserProfile(): Observable<BackendUserProfile> {
    return this.http.get<BackendUserProfile>(`${this.apiUrl}/api/user/profile`);
 }

 getAdminData(): Observable<{message : string}> {
    return this.http.get<{message : string}>(`${this.apiUrl}/api/user/admin-data`);
 }
}